using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using TFM_ACCOUNTING.Business.Services;

namespace TFM_ACCOUNTING.Desktop.Views;

public partial class CatalogView : UserControl
{
    public ServiceCatalog? Service { get; set; }
    private CatalogData data = new([], [], []);
    private ServiceItem current = new("");
    private PendingService? pending;
    private readonly List<Rate> rates = [];
    private readonly List<Period> periods = [];
    private int page;
    private bool loading, dirty, ratePending, periodPending;
    private static readonly CultureInfo Hu = CultureInfo.GetCultureInfo("hu-HU");

    public CatalogView()
    {
        InitializeComponent();
        Vat.ItemsSource = new[] { "", "27", "18", "5", "0", "TAM" };
        Vat.SelectionChanged += (_, _) => UpdateVatHint();
        Editor.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Changed), true);
        Editor.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler(Changed), true);
        Editor.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(Changed), true);
        Editor.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(Changed), true);
        Edit(new(""));
    }

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (loading || e.OriginalSource is ListBox or TabControl || e.OriginalSource is ToggleButton and not CheckBox) return;
        dirty = true;
        SaveError.Visibility = Visibility.Collapsed;
        if (e.OriginalSource is TextBox input)
        {
            if (input == Month || input == Gross) ratePending = true;
            if (input is DatePickerTextBox) periodPending = true;
        }
    }

    public bool MayLeave() => IsEnabled && (!dirty || AccountingUi.Confirm(Window.GetWindow(this),
        "Nem mentett szolgáltatás", "Elveted a módosításokat?", "Elvetés", "\uE74D", true));

    public async Task ReloadAsync()
    {
        if (Service is null) return;
        IsEnabled = false;
        try
        {
            var result = await Service.LoadAsync();
            if (result.Data is not { } loaded) { Feedback.Text = result.Message; return; }
            data = loaded;
            var company = FilterCompany.SelectedValue;
            FilterCompany.ItemsSource = new[] { new Choice(0, "Összes cég") }.Concat(data.Companies);
            FilterCompany.SelectedValue = company ?? 0;
            ShowPage();
            Edit(data.Items.FirstOrDefault(x => x.Id == current.Id) ?? new(""));
            Feedback.Text = "";
        }
        finally { IsEnabled = true; }
    }

    private void ShowPage()
    {
        loading = true;
        var term = Search.Text.Trim();
        var buyers = data.Partners.Where(x => x.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase))
            .Select(x => x.Id).ToHashSet();
        var items = data.Items.Where(x =>
            (FilterCompany.SelectedValue is not int id || id == 0 || x.CompanyId == id) &&
            (FilterKind.SelectedIndex == 0 || x.Recurring == (FilterKind.SelectedIndex == 2)) &&
            (FilterState.SelectedIndex == 0 || x.IsActive == (FilterState.SelectedIndex == 1)) &&
            (x.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
             x.InvoiceText.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
             buyers.Contains(x.PartnerId ?? 0))).ToArray();
        var count = Math.Max(1, (items.Length + 24) / 25);
        page = Math.Clamp(page, 0, count - 1);
        Rows.ItemsSource = items.Skip(page * 25).Take(25).ToArray();
        Previous.IsEnabled = page > 0;
        Next.IsEnabled = page + 1 < count;
        PageLabel.Text = $"{page+1}. oldal / {count}  ·  {items.Length} tétel";
        loading = false;
    }

    private void Edit(ServiceItem item)
    {
        loading = true;
        pending = null;
        SaveError.Visibility = ImportedVatHint.Visibility = Visibility.Collapsed;
        Buyer.IsEnabled = Issuer.IsEnabled = true;
        current = item;
        Rows.SelectedItem = item.Id == 0 ? null : item;
        Heading.Text = item.Id == 0 ? "Új szolgáltatás" : "Szolgáltatás szerkesztése";
        Tabs.SelectedIndex = 0;
        Kind.IsEnabled = item.Id == 0;
        Kind.SelectedIndex = item.Recurring ? 1 : 0;
        Active.IsChecked = item.IsActive;
        ItemName.Text = item.Name;
        InvoiceName.Text = item.InvoiceName;
        Buyer.ItemsSource = data.Partners.Where(p => p.Active || p.Id == item.PartnerId);
        Issuer.ItemsSource = data.Companies.Where(c => c.Active || c.Id == item.CompanyId);
        Buyer.SelectedValue = item.PartnerId;
        Issuer.SelectedValue = item.CompanyId;
        Basis.SelectedIndex = item.Daily == true ? 1 : 0;
        MeasureUnit.Text = item.Unit;
        Price.Text = item.Price?.ToString(Hu);
        Vat.SelectedItem = item.VatCode ?? "";
        Day.Text = (item.SuggestionDay ?? 25).ToString();
        Due.Text = (item.PaymentDays ?? 8).ToString();
        Continuous.IsChecked = item.Continuous ?? true;
        rates.Clear();
        rates.AddRange(item.Rates ?? []);
        periods.Clear();
        periods.AddRange(item.Periods ?? []);
        Month.Text = DateTime.Today.ToString("yyyy.MM");
        Gross.Clear();
        StartDate.SelectedDate = EndDate.SelectedDate = null;
        DisplayHistory();
        Feedback.Text = "";
        loading = dirty = periodPending = ratePending = false;
    }

    private async void ImportServices(object sender, RoutedEventArgs e)
    {
        if (Service == null || !MayLeave()) return;
        var company = FilterCompany.SelectedValue as int? ?? 0;
        IsEnabled = false;
        try
        {
            var result = await Service.PendingAsync();
            if (result.Data is not { } groups) { Feedback.Text = result.Message; return; }
            if (groups.Length == 0) { Feedback.Text = "Nincs feldolgozásra váró importált szolgáltatás."; return; }
            var catalog = await Service.LoadAsync();
            if (catalog.Data == null) { Feedback.Text = catalog.Message; return; }
            data = catalog.Data;
            var window = new ServiceImportWindow(Service, data, groups, company) { Owner = Window.GetWindow(this) };
            if (window.ShowDialog() != true || window.Selection is not { } selected) return;
            var template = selected.Template(window.Regular);
            Edit(template);
            pending = selected;
            UpdateVatHint();
            Buyer.IsEnabled = Issuer.IsEnabled = Kind.IsEnabled = false;
            Heading.Text = $"Import • {selected.Lines.Length} számlatétel";
            if (window.Regular)
            {
                if (!selected.Daily && !selected.Monthly) Basis.SelectedIndex = -1;
                Gross.Text = selected.Daily || selected.Monthly ? selected.UnitPrice.ToString(Hu) : "";
                ratePending = true;
            }
            dirty = true;
            Feedback.Text = (template.VatCode == null ? "Válassz alapértelmezett áfakódot. " : "") +
                (window.Regular ? "Ellenőrizd az elszámolást, add hozzá a díjat a megfelelő kezdőhónappal és rögzítsd az aktív időszakot." :
                    "Ellenőrizd a sablont. Mentéskor az összes kijelölt számlatételt hozzárendeljük.");
        }
        finally { IsEnabled = true; }
    }

    private void UpdateVatHint()
    {
        if (pending == null || Kind.SelectedIndex != 1 || !string.IsNullOrWhiteSpace(Vat.SelectedItem as string))
        {
            ImportedVatHint.Visibility = Visibility.Collapsed;
            return;
        }
        ImportedVatHint.Text = $"A számlán szereplő áfakód: {pending.Latest.Vat}. Válaszd ki a szolgáltatás alapértelmezett áfakódját. Az AAM státuszt számlázáskor a saját cég adatai alapján kezeli a program.";
        ImportedVatHint.Visibility = Visibility.Visible;
    }

    private void ChangeKind(object sender, SelectionChangedEventArgs e)
    {
        var recurring = Kind.SelectedIndex == 1;
        Regular.Visibility = Defaults.Visibility = RatesTab.Visibility = PeriodsTab.Visibility =
            recurring ? Visibility.Visible : Visibility.Collapsed;
        Occasional.Visibility = recurring ? Visibility.Collapsed : Visibility.Visible;
        NameLabel.Text = recurring ? "Belső megnevezés *" : "Megnevezés *";
        UnitLabel.Text = "Mennyiségi egység" + (recurring ? " *" : "");
        VatLabel.Text = "Áfakód" + (recurring ? " *" : "");
        if (!loading && recurring && string.IsNullOrWhiteSpace(MeasureUnit.Text))
            MeasureUnit.Text = Basis.SelectedIndex == 1 ? "nap" : "hó";
    }

    private void ChangeBasis(object sender, SelectionChangedEventArgs e)
    {
        if (!loading && Basis.SelectedIndex >= 0) MeasureUnit.Text = Basis.SelectedIndex == 1 ? "nap" : "hó";
    }

    private void DisplayHistory()
    {
        rates.Sort((a,b) => b.From.CompareTo(a.From));
        periods.Sort((a,b) => a.Start.CompareTo(b.Start));
        RateRows.ItemsSource = rates.Select(r => $"{r.From:yyyy.MM}   ·   {r.Gross.ToString("N2", Hu)} Ft").ToArray();
        PeriodRows.ItemsSource = periods.Select(p => $"{p.Start:yyyy.MM.dd.} – {p.End?.ToString("yyyy.MM.dd.") ?? "folyamatos"}").ToArray();
        Summary.Text = $"Díjtörténet: {rates.Count} díj   ·   Aktív időszakok: {periods.Count}";
        if (!loading) { dirty = true; Feedback.Text = "A módosításokat a Mentés gombbal véglegesítheted."; }
    }

    private static bool Amount(string value, out decimal result) =>
        decimal.TryParse(value.Replace(" ", "").Replace(".", ","), NumberStyles.AllowDecimalPoint, Hu, out result)
        && result > 0 && result < 10000000000000000m && decimal.Round(result, 2) == result;

    private void PickRate(object sender, SelectionChangedEventArgs e)
    {
        if (RateRows.SelectedIndex < 0) return;
        var rate = rates[RateRows.SelectedIndex];
        Month.Text = rate.From.ToString("yyyy.MM");
        Gross.Text = rate.Gross.ToString(Hu);
        ratePending = false;
    }

    private void PickPeriod(object sender, SelectionChangedEventArgs e)
    {
        if (PeriodRows.SelectedIndex < 0) return;
        var period = periods[PeriodRows.SelectedIndex];
        StartDate.SelectedDate = period.Start.ToDateTime(TimeOnly.MinValue);
        EndDate.SelectedDate = period.End?.ToDateTime(TimeOnly.MinValue);
        periodPending = false;
    }

    private void AddRate(object sender, RoutedEventArgs e)
    {
        if (!DateOnly.TryParseExact(Month.Text.Trim()+".01", "yyyy.MM.dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var from) || !Amount(Gross.Text, out var gross))
        { Feedback.Text = "Adj meg egy kezdőhónapot (pl. 2026.11) és pozitív bruttó díjat."; return; }
        rates.RemoveAll(x => x.From == from);
        rates.Add(new(from, gross));
        Gross.Clear();
        ratePending = false;
        DisplayHistory();
    }

    private void AddPeriod(object sender, RoutedEventArgs e)
    {
        if (StartDate.SelectedDate is not DateTime start || EndDate.SelectedDate < start)
        { Feedback.Text = "Ellenőrizd a kezdőnapot és a zárónapot."; return; }
        var from = DateOnly.FromDateTime(start);
        DateOnly? end = EndDate.SelectedDate is DateTime date ? DateOnly.FromDateTime(date) : null;
        if (periods.Any(p => p.Start != from && (end is null || p.Start <= end) && (p.End is null || p.End >= from)))
        { Feedback.Text = "Az új időszak átfed egy másik időszakot."; return; }
        periods.RemoveAll(x => x.Start == from);
        periods.Add(new(from, end));
        StartDate.SelectedDate = EndDate.SelectedDate = null;
        periodPending = false;
        DisplayHistory();
    }

    private void DeleteRate(object sender, RoutedEventArgs e)
    {
        if (RateRows.SelectedIndex < 0) return;
        rates.RemoveAt(RateRows.SelectedIndex);
        Gross.Clear();
        ratePending = false;
        DisplayHistory();
    }

    private void DeletePeriod(object sender, RoutedEventArgs e)
    {
        if (PeriodRows.SelectedIndex < 0) return;
        periods.RemoveAt(PeriodRows.SelectedIndex);
        StartDate.SelectedDate = EndDate.SelectedDate = null;
        periodPending = false;
        DisplayHistory();
    }

    private void ShowSaveError(string message, Control? field = null, TabItem? tab = null)
    {
        if (tab != null) Tabs.SelectedItem = tab;
        else if (field != null) Tabs.SelectedIndex = 0;
        Feedback.Text = "";
        SaveError.Text = "Sikertelen mentés. " + message;
        SaveError.Visibility = Visibility.Visible;
        if (field == null) return;
        Dispatcher.InvokeAsync(() =>
        {
            field.BringIntoView();
            field.Focus();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private async void Save(object sender, RoutedEventArgs e)
    {
        if (Service is null) return;
        var recurring = Kind.SelectedIndex == 1;
        if (recurring && Basis.SelectedIndex < 0)
        {
            ShowSaveError("Válassz havi vagy napi elszámolást, és ellenőrizd a hozzá tartozó díjat.", Basis);
            return;
        }
        if (recurring && string.IsNullOrWhiteSpace(MeasureUnit.Text))
        {
            ShowSaveError("Add meg a mennyiségi egységet.", MeasureUnit);
            return;
        }
        if (recurring && string.IsNullOrWhiteSpace(Vat.SelectedItem as string))
        {
            ShowSaveError("Válaszd ki a szolgáltatás alapértelmezett áfakódját.", Vat);
            return;
        }
        if (recurring && (ratePending || periodPending))
        {
            ShowSaveError(ratePending ? "Add hozzá a beírt díjat a díjtörténethez." : "Add hozzá a beírt időszakot a listához.",
                tab: ratePending ? RatesTab : PeriodsTab);
            return;
        }
        var vat = Vat.SelectedItem as string;
        var item = new ServiceItem(ItemName.Text.Trim(), recurring, current.Id, current.Version,
            string.IsNullOrWhiteSpace(MeasureUnit.Text) ? null : MeasureUnit.Text.Trim(),
            string.IsNullOrEmpty(vat) ? null : vat, IsActive: Active.IsChecked == true);
        if (recurring)
        {
            item = item with
            {
                InvoiceName = InvoiceName.Text.Trim(), CompanyId = Issuer.SelectedValue as int?,
                PartnerId = Buyer.SelectedValue as int?, Daily = Basis.SelectedIndex == 1,
                SuggestionDay = int.TryParse(Day.Text, out var day) ? day : null,
                PaymentDays = int.TryParse(Due.Text, out var due) ? due : null,
                Continuous = Continuous.IsChecked == true, Rates = rates.ToArray(), Periods = periods.ToArray()
            };
        }
        else if (!string.IsNullOrWhiteSpace(Price.Text))
        {
            if (!Amount(Price.Text, out var price)) { ShowSaveError("Érvénytelen bruttó díj.", Price); return; }
            item = item with { Price = price };
        }
        if (item.ValidationError() is string error)
        {
            ShowSaveError(error, tab: recurring && rates.Count == 0 ? RatesTab :
                recurring && periods.Count == 0 ? PeriodsTab : null);
            return;
        }
        IsEnabled = false;
        try
        {
            ServiceItem saved;
            if (pending != null)
            {
                var result = await Service.ResolveAsync(pending, create: item);
                if (result.Data == null) { ShowSaveError(result.Message ?? "Ellenőrizd a megadott adatokat."); return; }
                saved = result.Data;
            }
            else
            {
                var result = await Service.SaveAsync(item);
                if (result.Data == null) { ShowSaveError(result.Message ?? "Ellenőrizd a megadott adatokat."); return; }
                saved = result.Data;
            }
            data = data with { Items = data.Items.Where(x => x.Id != saved.Id).Append(saved).OrderBy(x => x.Name).ThenBy(x => x.Id).ToArray() };
            ShowPage();
            Edit(saved);
            Feedback.Text = $"Mentve: {saved.Name}";
        }
        finally { IsEnabled = true; }
    }

    private void SelectRow(object sender, SelectionChangedEventArgs e)
    {
        if (loading || Rows.SelectedItem is not ServiceItem selected) return;
        if (MayLeave()) Edit(selected);
        else
        {
            loading = true;
            Rows.SelectedItem = current.Id == 0 ? null : current;
            loading = false;
        }
    }

    private void NewItem(object sender, RoutedEventArgs e) { if (MayLeave()) Edit(new("")); }
    private async void Refresh(object sender, RoutedEventArgs e) { if (MayLeave()) await ReloadAsync(); }
    private void SearchKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) Filter(sender, e); }
    private void Filter(object sender, RoutedEventArgs e) { page = 0; ShowPage(); }
    private void Page(object sender, RoutedEventArgs e) { page += sender == Next ? 1 : -1; ShowPage(); }
}
