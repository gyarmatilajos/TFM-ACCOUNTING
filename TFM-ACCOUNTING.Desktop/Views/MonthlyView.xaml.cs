using System.Globalization;
using TFM_ACCOUNTING.Data.Entities;
using System.Windows;
using System.Windows.Controls;
using TFM_ACCOUNTING.Business.Services;

namespace TFM_ACCOUNTING.Desktop.Views;

public partial class MonthlyView : UserControl
{
    private static readonly CultureInfo Hu = CultureInfo.GetCultureInfo("hu-HU");
    private DateOnly month = FirstOfMonth();
    private CatalogData? data;
    private MonthlySuggestion[] visible = [];
    public DraftService? Drafts { get; set; }
    private DraftList drafts = new([], [], []);
    private sealed record DraftRow(InvoiceDraft Draft, string Buyer, string Company)
    {
        public decimal Gross => Draft.Lines.Sum(x => x.Gross);
    }

    public ServiceCatalog? Service { get; set; }

    public MonthlyView() => InitializeComponent();

    private static DateOnly FirstOfMonth()
    {
        var date = DateTime.Today;
        return new(date.Year, date.Month, 1);
    }

    public async Task ReloadAsync()
    {
        if (Service is null) return;
        IsEnabled = false;
        try
        {
            data = null;
            DraftGrid.ItemsSource = null;
            Separate.IsEnabled = Merge.IsEnabled = false;
            Notice.Text = "";
            Rows.ItemsSource = null;
            Details.Text = Total.Text = "";
            Empty.Text = "Ajánlások betöltése…";
            var result = await Service.LoadAsync();
            if (result.Data is not { } loaded)
            {
                Empty.Text = result.Message;
                return;
            }
            if (Drafts != null)
            {
                var response = await Drafts.LoadAsync();
                if (response.Data is not { } list)
                {
                    Empty.Text = response.Message;
                    return;
                }
                drafts = list;
            }
            Display(loaded);
        }
        finally { IsEnabled = true; }
    }

    public void Display(CatalogData loaded)
    {
        data = null;
        SetChoices(Company, loaded.Companies, "Összes cég");
        SetChoices(Buyer, loaded.Partners, "Összes vevő");
        data = loaded;
        RenderMonth();
    }

    private static void SetChoices(ComboBox box, Choice[] choices, string all)
    {
        var selected = box.SelectedValue;
        box.ItemsSource = new[] { new Choice(0, all) }.Concat(choices.Where(x => x.Active)).ToArray();
        box.SelectedValue = selected ?? 0;
        if (box.SelectedIndex < 0) box.SelectedIndex = 0;
    }

    private void RenderMonth()
    {
        MonthLabel.Content = month.ToString("yyyy. MMMM", Hu);
        Previous.IsEnabled = month > DateOnly.MinValue;
        Next.IsEnabled = month < new DateOnly(9999, 12, 1);
        if (data is null) return;
        if (DraftsTab.IsChecked == true)
        {
            ShowDrafts(data);
            return;
        }
        var reserved = drafts.Items.SelectMany(x => x.Lines).Where(x => x.SourceMonth == month)
            .Select(x => x.ServiceId).ToHashSet();
        var candidates = MonthlySuggestion.Build(data, month, DateOnly.FromDateTime(DateTime.Today))
            .Where(x => !reserved.Contains(x.Service.Id))
            .Where(x => (Company.SelectedValue is not int company || company == 0 || x.Company.Id == company)
                && (Buyer.SelectedValue is not int buyer || buyer == 0 || x.Buyer.Id == buyer)).ToArray();
        visible = candidates.Where(x => Preview.IsChecked == true || !x.Upcoming).ToArray();
        Rows.ItemsSource = visible;
        Empty.Text = visible.Length > 0 ? "" : candidates.Length == 0 ?
            "Ehhez a szűréshez nincs további ajánlás. A mentett tételeket a Piszkozatok fülön találod." :
            $"Az első ajánlás {candidates.Min(x => x.AvailableFrom):yyyy.MM.dd.} napján jelenik meg. Előnézethez jelöld be a „Várható tételek is” mezőt.";
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var selected = Rows.SelectedItems.Cast<MonthlySuggestion>().ToArray();
        AllRows.IsChecked = selected.Length > 0 && selected.Length == visible.Length;
        Separate.IsEnabled = selected.Length > 0 && selected.All(x => !x.Upcoming);
        Merge.IsEnabled = Separate.IsEnabled && selected.Length > 1 && DraftService.Compatible(selected);
        Notice.Text = selected.Any(x => x.Upcoming) ? "A várható tételek az ajánlás napjától tehetők piszkozatba." :
            selected.Length > 1 && !Merge.IsEnabled ? "Az összevonáshoz azonos cég, vevő, fizetési határidő és elszámolási mód szükséges." : "";
        var items = selected.Length > 0 ? selected : visible;
        Total.Text = $"Bruttó {items.Sum(x => x.Gross).ToString("#,0.##", Hu)} Ft";
        Details.Text = selected.Length switch
        {
            0 => $"{visible.Length} tétel · ebből {visible.Count(x => x.Upcoming)} várható",
            1 => selected[0].Calculation,
            _ => $"{selected.Length} kijelölt tétel"
        };
    }

    private void ShowDrafts(CatalogData catalog)
    {
        var list = drafts.Items.Where(d => d.Lines.Any(l => l.SourceMonth == month) &&
            (Company.SelectedValue is not int c || c == 0 || c == d.OwnCompanyId) &&
            (Buyer.SelectedValue is not int b || b == 0 || b == d.PartnerId))
            .Select(d => new DraftRow(d, catalog.Partners.FirstOrDefault(p => p.Id == d.PartnerId)?.Name ?? "–",
                catalog.Companies.FirstOrDefault(c => c.Id == d.OwnCompanyId)?.Name ?? "–")).ToArray();
        DraftGrid.ItemsSource = list;
        Empty.Text = list.Length == 0 ? "Erre a hónapra és szűrésre nincs piszkozat." : "";
        Total.Text = $"Bruttó {list.Sum(x => x.Gross).ToString("#,0.##", Hu)} Ft";
        Details.Text = $"{list.Length} piszkozat";
    }

    private void SwitchTab(object sender, RoutedEventArgs e)
    {
        Notice.Text = "";
        var showDrafts = DraftsTab.IsChecked == true;
        DraftGrid.Visibility = DraftActions.Visibility = showDrafts ? Visibility.Visible : Visibility.Collapsed;
        Preview.Visibility = Rows.Visibility = CreateActions.Visibility = showDrafts ? Visibility.Collapsed : Visibility.Visible;
        RenderMonth();
    }

    private void ToggleSuggestion(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not System.Windows.Media.Visual source ||
            ItemsControl.ContainerFromElement(Rows, source) is not DataGridRow row) return;

        // Handle the checkbox before DataGrid selects the row on mouse-down.
        for (DependencyObject element = source; element != null && element != row;
             element = System.Windows.Media.VisualTreeHelper.GetParent(element))
        {
            if (element is not CheckBox) continue;
            e.Handled = true;
            row.IsSelected = !row.IsSelected;
            return;
        }
    }

    private void SelectAllRows(object sender, RoutedEventArgs e)
    {
        if (AllRows.IsChecked == true) Rows.SelectAll();
        else Rows.UnselectAll();
    }

    private async void Create(object sender, RoutedEventArgs e)
    {
        if (Drafts is null || !IsEnabled) return;
        var selected = Rows.SelectedItems.Cast<MonthlySuggestion>().ToArray();
        IsEnabled = false;
        try
        {
            var response = await Drafts.CreateAsync(selected, sender == Merge);
            if (!response.IsSuccess) { Notice.Text = response.Message; return; }
            DraftsTab.IsChecked = true;
            Company.SelectedValue = 0;
            SwitchTab(sender, e);
            await ReloadAsync();
            Notice.Text = $"{response.Data} piszkozat elkészült.";
        }
        finally { IsEnabled = true; }
    }

    private async void OpenDraft(object sender, RoutedEventArgs e)
    {
        if (Drafts is null || data is null || DraftGrid.SelectedItem is not DraftRow row) return;
        var window = new DraftEditor(Drafts, row.Draft, data, drafts) { Owner = Window.GetWindow(this) };
        if (window.ShowDialog() == true)
        {
            Company.SelectedValue = 0;
            await ReloadAsync();
        }
    }

    private async void DeleteDraft(object sender, RoutedEventArgs e)
    {
        if (Drafts is null || DraftGrid.SelectedItem is not DraftRow row) return;
        if (!AccountingUi.Confirm(Window.GetWindow(this), "Piszkozat törlése",
            $"Törlöd a(z) {row.Draft.Id}. piszkozatot? A hozzá tartozó ajánlások felszabadulnak.", "Törlés", "\uE74D", true)) return;
        IsEnabled = false;
        try
        {
            var response = await Drafts.ChangeAsync(row.Draft, null);
            if (!response.IsSuccess) { Notice.Text = response.Message; return; }
            await ReloadAsync();
        }
        finally { IsEnabled = true; }
    }

    private void MoveMonth(object sender, RoutedEventArgs e)
    {
        month = month.AddMonths(sender == Previous ? -1 : 1);
        RenderMonth();
    }

    private void Today(object sender, RoutedEventArgs e)
    {
        month = FirstOfMonth();
        RenderMonth();
    }

    private void Filter(object sender, RoutedEventArgs e) { if (data is not null) RenderMonth(); }
    private void Selection(object sender, SelectionChangedEventArgs e) { if (data is not null) UpdateSummary(); }
    private async void Refresh(object sender, RoutedEventArgs e) => await ReloadAsync();
}
