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
    public InvoiceIssuingService? Issuing { get; set; }
    public TFM_ACCOUNTING.Business.Attachments.AttachmentFolderSettings? Folder { get; set; }
    public TFM_ACCOUNTING.Business.OwnCompanies.IOwnCompanyService? Companies { get; set; }
    public DraftService? Drafts { get; set; }
    private DraftList drafts = new([], [], []);
    internal static string InvoiceSortKey(string number)
    {
        // Keep the prefix and year intact. Invoice numbers are at most 100 characters.
        var start = number.Length;
        while (start > 0 && char.IsAsciiDigit(number[start - 1])) start--;
        return start == number.Length ? number : number[..start] + number[start..].PadLeft(100, '0');
    }

    private sealed record DraftRow(InvoiceDraft Draft, string Buyer, string Company)
    {
        public string IdentifierSortKey => InvoiceSortKey(Identifier);
        public string Identifier => Draft.InvoiceNumber ?? (Draft.ExternalId != null ? "Ellenőrzésre vár" : $"Piszkozat #{Draft.Id}");
        public decimal Gross => Draft.CorrectionGross ?? (Draft.OriginalNumber == null ? 1 : -1) * Draft.Lines.Sum(x => x.Gross);
        public Visibility MenuVisibility => Draft.InvoiceNumber != null && Draft.ExternalId != null &&
            Draft.CorrectionOf == null && (Draft.ReversalState is null or "Done" or "Corrected") && Draft.OriginalNumber == null ? Visibility.Visible : Visibility.Collapsed;
        public Visibility BadgeVisibility => Draft.InvoiceNumber == null && Draft.CorrectionOf == null ? Visibility.Collapsed : Visibility.Visible;
        public string Badge => Draft.CorrectionOf != null ? "Helyesbítő · " + Draft.CorrectionOf :
            Draft.OriginalNumber != null ? "Sztornó · " + Draft.OriginalNumber :
            Draft.ReversalState switch { null => "Normál", "Corrected" => "Helyesbített", "Correcting" => "Helyesbítés folyamatban", "Done" => "Sztornózott", _ => "Sztornó ellenőrzése" };
        public string BadgeColor => Draft.CorrectionOf != null ? "#D5E9FF" : Draft.OriginalNumber != null ? "#E3E8EE" :
            Draft.ReversalState switch { null => "#D4F5E4", "Done" => "#FFDCDC", _ => "#FFE9BE" };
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
        if (DraftsTab.IsChecked == true || InvoicesTab.IsChecked == true)
        {
            ShowDrafts(data);
            return;
        }
        var reserved = drafts.Items.SelectMany(x => x.Lines).Where(x => x.SourceMonth == month)
            .Where(x => x.ServiceId.HasValue).Select(x => x.ServiceId!.Value).ToHashSet();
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
        var list = drafts.Items.Where(d => (InvoicesTab.IsChecked == true ? d.InvoiceNumber != null : d.InvoiceNumber == null) &&
            (d.CorrectionOf != null ? d.PeriodStart.Year == month.Year && d.PeriodStart.Month == month.Month :
                d.Lines.Any(l => l.SourceMonth == month)) &&
            (Company.SelectedValue is not int c || c == 0 || c == d.OwnCompanyId) &&
            (Buyer.SelectedValue is not int b || b == 0 || b == d.PartnerId))
            .Select(d => new DraftRow(d, catalog.Partners.FirstOrDefault(p => p.Id == d.PartnerId)?.Name ?? "–",
                catalog.Companies.FirstOrDefault(c => c.Id == d.OwnCompanyId)?.Name ?? "–")).ToArray();
        DraftGrid.ItemsSource = list;
        var noun = InvoicesTab.IsChecked == true ? "számla" : "piszkozat";
        Empty.Text = list.Length == 0 ? $"Erre a hónapra és szűrésre nincs {noun}." : "";
        Total.Text = $"Bruttó {list.Sum(x => x.Gross).ToString("#,0.##", Hu)} Ft";
        Details.Text = $"{list.Length} {noun}";
    }

    private void SwitchTab(object sender, RoutedEventArgs e)
    {
        Notice.Text = "";
        var invoices = InvoicesTab.IsChecked == true;
        ActionsColumn.Visibility = invoices ? Visibility.Visible : Visibility.Collapsed;
        EditDraftButton.Visibility = DeleteDraftButton.Visibility = invoices ? Visibility.Collapsed : Visibility.Visible;
        OpenPdfButton.Visibility = invoices ? Visibility.Visible : Visibility.Collapsed;
        IssueButton.Style = (Style)FindResource(invoices ? "RoundedButton" : "PrimaryButton");
        IssueButton.Content = invoices ? "PDF pótlása" : "Számla kiállítása";
        var showDrafts = DraftsTab.IsChecked == true || invoices;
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

    private async void NewInvoice(object sender, RoutedEventArgs e)
    {
        if (Drafts is null || data is null) return;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var draft = new InvoiceDraft { IssueDate = today, DueDate = today.AddDays(8), PerformanceDate = today,
            PeriodStart = month, PeriodEnd = month.AddDays(DateTime.DaysInMonth(month.Year, month.Month) - 1) };
        var window = new DraftEditor(Drafts, draft, data, drafts) { Owner = Window.GetWindow(this) };
        if (window.ShowDialog() != true) return;
        DraftsTab.IsChecked = true;
        Company.SelectedValue = Buyer.SelectedValue = 0;
        SwitchTab(sender, e);
        await AfterEditorAsync(window);
    }
    private async void OpenDraft(object sender, RoutedEventArgs e)
    {
        if (Drafts is null || data is null || DraftGrid.SelectedItem is not DraftRow row) return;
        if (row.Draft.InvoiceNumber != null) { OpenPdf(sender, e); return; }
        if (row.Draft.ExternalId != null) { Notice.Text = "A beküldött piszkozat zárolva van. Ellenőrizd a kiállítás eredményét."; return; }
        var window = new DraftEditor(Drafts, row.Draft, data, drafts) { Owner = Window.GetWindow(this) };
        if (window.ShowDialog() == true)
        {
            Company.SelectedValue = 0;
            await AfterEditorAsync(window);
        }
    }

    private void ShowInvoiceMenu(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: DraftRow row } button || row.MenuVisibility != Visibility.Visible) return;
        DraftGrid.SelectedItem = row;
        var menu = new ContextMenu { Style = (Style)FindResource("InvoiceMenu"), VerticalOffset = 3, PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var copy = new MenuItem { Header = "Számla másolása", Icon = "\uE8C8",
            Foreground = (System.Windows.Media.Brush)FindResource("Ink"), Tag = FindResource("InformationSurface") };
        copy.Click += async (_, _) => await CopyInvoiceAsync(row);
        menu.Items.Add(copy);
        if (row.Draft.ReversalState is null or "Corrected")
        {
            var correct = new MenuItem { Header = "Helyesbítő számla készítése", Icon = "\uE70F",
                Foreground = (System.Windows.Media.Brush)FindResource("Ink"), Tag = FindResource("InformationSurface") };
            correct.Click += async (_, _) => await CorrectAsync(row);
            menu.Items.Add(correct);
        }
        if (row.Draft.ReversalState == null)
        {
            var item = new MenuItem { Header = "Számla sztornózása", Icon = "\uE7A7", Tag = "#FCEDED",
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(162, 56, 56)) };
            item.Click += (_, _) => Reverse(row);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private async Task CorrectAsync(DraftRow row)
    {
        if (Drafts == null || data == null || !IsEnabled) return;
        var correction = InvoiceCorrection.Start(row.Draft, drafts.Items, DateOnly.FromDateTime(DateTime.Today));
        var editor = new DraftEditor(Drafts, correction, data, drafts) { Owner = Window.GetWindow(this) };
        if (editor.ShowDialog() != true) return;
        month = new DateOnly(correction.PeriodStart.Year, correction.PeriodStart.Month, 1);
        DraftsTab.IsChecked = true;
        Company.SelectedValue = Buyer.SelectedValue = 0;
        SwitchTab(this, new RoutedEventArgs());
        await AfterEditorAsync(editor);
    }

    private async Task CopyInvoiceAsync(DraftRow row)
    {
        if (Drafts == null || data == null || row.MenuVisibility != Visibility.Visible) return;
        var copy = DraftService.CopyInvoice(row.Draft, DateOnly.FromDateTime(DateTime.Today));
        var editor = new DraftEditor(Drafts, copy, data, drafts) { Owner = Window.GetWindow(this) };
        editor.Heading.Text = $"Új piszkozat · {row.Identifier} másolata";
        if (editor.ShowDialog() != true || editor.SavedDraft is not { } saved) return;
        month = new DateOnly(saved.PeriodStart.Year, saved.PeriodStart.Month, 1);
        DraftsTab.IsChecked = true;
        Company.SelectedValue = Buyer.SelectedValue = 0;
        SwitchTab(this, new RoutedEventArgs());
        await AfterEditorAsync(editor);
    }

    private void AgentWaiting(bool waiting) =>
        AgentWait.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;

    private async void Reverse(DraftRow row)
    {
        if (!IsEnabled || Issuing == null || Companies == null || Folder == null) return;
        var dialog = new ReverseWindow { Owner = Window.GetWindow(this) };
        dialog.Details.Text = $"{row.Identifier}  ·  {row.Company}\n{row.Buyer}\nBruttó {row.Gross:N2} Ft     Sztornó {(-row.Gross):N2} Ft";
        dialog.Release.Visibility = row.Draft.Lines.Any(l => l.ServiceId != null) ? Visibility.Visible : Visibility.Collapsed;
        if (dialog.ShowDialog() != true) return;
        IsEnabled = false;
        try
        {
            var company = (await Companies.GetAsync(row.Draft.OwnCompanyId)).Data;
            if (company == null) { Notice.Text = "A saját cég nem érhető el."; return; }
            var key = WindowsCredentials.ReadSecret("TFM Accounting/SzamlaAgent/" +
                TFM_ACCOUNTING.Business.OwnCompanies.AgentVerification.NormalizeTaxNumber(company.TaxNumber));
            var folder = Folder.Read().Data;
            if (key == null || string.IsNullOrWhiteSpace(folder)) { Notice.Text = "Hiányzik az Agent-kulcs vagy a mappa."; return; }
            var result = await Issuing.ReverseAsync(row.Draft, key, folder, dialog.Reason.Text,
                dialog.Release.IsChecked == true && dialog.Release.Visibility == Visibility.Visible, AgentWaiting);
            await ReloadAsync();
            Notice.Text = result.Message;
            if (result.IsSuccess && dialog.CopyDraft.IsChecked == true)
            {
                IsEnabled = true;
                await CopyInvoiceAsync(row);
            }
        }
        finally { IsEnabled = true; }
    }

    private async void Issue(object sender, RoutedEventArgs e)
    {
        if (DraftGrid.SelectedItem is DraftRow row) await IssueRowAsync(row);
    }

    private async Task AfterEditorAsync(DraftEditor window)
    {
        await ReloadAsync();
        if (window.RequestedInvoice is not { } saved || data == null) return;
        var buyer = data.Partners.FirstOrDefault(x => x.Id == saved.PartnerId);
        if (buyer == null) { Notice.Text = "Piszkozat mentve. A vevő nem található."; return; }
        await IssueRowAsync(new DraftRow(saved, buyer.Name, ""));
    }

    private async Task IssueRowAsync(DraftRow row)
    {
        if (Issuing is null || Companies is null || Folder is null) return;
        var company = (await Companies.GetAsync(row.Draft.OwnCompanyId)).Data;
        if (company == null) { Notice.Text = "A cég nem érhető el."; return; }
        var key = WindowsCredentials.ReadSecret("TFM Accounting/SzamlaAgent/" +
            TFM_ACCOUNTING.Business.OwnCompanies.AgentVerification.NormalizeTaxNumber(company.TaxNumber));
        var folder = Folder.Read();
        if (key == null || string.IsNullOrWhiteSpace(folder.Data)) { Notice.Text = "Hiányzik az Agent-kulcs vagy a csatolmányok mappája."; return; }
        var title = row.Draft.CorrectionOf is string number ? $"Helyesbítés · {number}" : "Számla kiállítása";
        if (row.Draft.ExternalId == null && !AccountingUi.Confirm(Window.GetWindow(this), title,
            $"{company.Name} – {row.Buyer}\nBruttó {row.Gross:N2} Ft\nA beállított Számla Agent-fiókban számla készül. Folytatod?",
            "Kiállítás", "\uE8A5", true)) return;
        IsEnabled = false;
        try
        {
            var result = await Issuing.IssueAsync(row.Draft, key, folder.Data, AgentWaiting);
            await ReloadAsync();
            Notice.Text = result.Message;
        }
        finally { IsEnabled = true; }
    }

    private void OpenPdf(object sender, RoutedEventArgs e)
    {
        if (DraftGrid.SelectedItem is not DraftRow row || row.Draft.PdfPath == null || Folder?.Read().Data is not string root)
        { Notice.Text = "A PDF még nem lett mentve."; return; }
        var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, row.Draft.PdfPath));
        if (!path.StartsWith(System.IO.Path.GetFullPath(root).TrimEnd(System.IO.Path.DirectorySeparatorChar) +
            System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(path))
        { Notice.Text = "A PDF nem érhető el. A kiállítás ellenőrzésével pótolható."; return; }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        { Notice.Text = "Nem sikerült megnyitni a PDF-et."; }
    }
    private async void DeleteDraft(object sender, RoutedEventArgs e)
    {
        if (Drafts is null || DraftGrid.SelectedItem is not DraftRow row) return;
        if (!AccountingUi.Confirm(Window.GetWindow(this), "Piszkozat törlése",
            row.Draft.CorrectionOf != null ? $"Törlöd a(z) {row.Draft.CorrectionOf} helyesbítő piszkozatát? A kiállított számlák változatlanok maradnak." :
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
