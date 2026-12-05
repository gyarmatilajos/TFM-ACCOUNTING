using System.ComponentModel;
using System.Globalization;
using System.Windows;
using TFM_ACCOUNTING.Business.Services;
using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Desktop.Views;

public partial class DraftEditor : Window
{
    private static readonly CultureInfo Hu = CultureInfo.GetCultureInfo("hu-HU");
    private readonly DraftService service;
    private readonly InvoiceDraft draft;
    private readonly DraftList list;
    private readonly System.Collections.ObjectModel.ObservableCollection<LineInput> inputs;
    private bool saving;
    private string? automaticNote;
    private bool changingPeriod;

    public DraftEditor(DraftService service, InvoiceDraft draft, CatalogData catalog, DraftList list)
    {
        InitializeComponent();
        this.service = service;
        this.draft = draft;
        this.list = list;
        Heading.Text = $"Piszkozat #{draft.Id}   ·   {catalog.Partners.FirstOrDefault(x => x.Id == draft.PartnerId)?.Name}";
        Buyer.ItemsSource = catalog.Partners.Where(x => x.Active || x.Id == draft.PartnerId);
        Buyer.SelectedValue = draft.PartnerId;
        Buyer.IsEnabled = draft.Id == 0;
        Templates.ItemsSource = catalog.Items.Where(x => !x.Recurring && x.IsActive).ToArray();
        Heading.Text = draft.Id == 0 ? "Új számla – piszkozat" : Heading.Text;
        Issuer.ItemsSource = catalog.Companies.Where(x => x.Active);
        Issuer.SelectedValue = draft.OwnCompanyId;
        Payment.ItemsSource = list.Methods.Where(x => x.Active);
        Payment.SelectedValue = draft.PaymentMethodId;
        if (draft.Id == 0)
        {
            Issuer.SelectedItem = catalog.Companies.FirstOrDefault(x => x.Active);
            Payment.SelectedItem = list.Methods.FirstOrDefault(x => x.Active && x.Id == 1) ?? list.Methods.FirstOrDefault(x => x.Active);
        }
        Continuous.IsChecked = draft.Continuous;
        Issue.SelectedDate = draft.IssueDate.ToDateTime(TimeOnly.MinValue);
        Due.SelectedDate = draft.DueDate.ToDateTime(TimeOnly.MinValue);
        Performance.SelectedDate = draft.PerformanceDate.ToDateTime(TimeOnly.MinValue);
        Start.SelectedDate = draft.PeriodStart.ToDateTime(TimeOnly.MinValue);
        End.SelectedDate = draft.PeriodEnd.ToDateTime(TimeOnly.MinValue);
        Notes.Text = draft.Notes;
        if (draft.Continuous)
        {
            automaticNote = DraftService.AccountingNote(draft.PeriodStart, draft.PeriodEnd);
            if (string.IsNullOrWhiteSpace(Notes.Text)) Notes.Text = automaticNote;
        }
        inputs = new(draft.Lines.Select(line => new LineInput(line)));
        Lines.ItemsSource = inputs;
        foreach (var date in new[] { Issue, Due, Start, End, Performance })
            date.SelectedDateChanged += (_, _) => { if (!changingPeriod) Refresh(); };
        Issuer.SelectionChanged += (_, _) => Refresh();
        Continuous.Click += (_, _) => Refresh();
        Lines.AddHandler(System.Windows.Controls.TextBox.TextChangedEvent,
            new System.Windows.Controls.TextChangedEventHandler((_, _) => QueueRefresh()));
        Lines.AddHandler(System.Windows.Controls.ComboBox.SelectionChangedEvent,
            new System.Windows.Controls.SelectionChangedEventHandler((_, _) => QueueRefresh()));
        Closing += (_, e) => e.Cancel = saving;
        Refresh();
    }

    private void MovePeriod(object sender, RoutedEventArgs e)
    {
        var reference = Start.SelectedDate ?? draft.PeriodStart.ToDateTime(TimeOnly.MinValue);
        var first = new DateTime(reference.Year, reference.Month, 1);
        var shift = sender == PreviousMonth ? -1 : sender == NextMonth ? 1 : 0;
        if ((shift < 0 && first == DateTime.MinValue) || (shift > 0 && first.Year == 9999 && first.Month == 12)) return;
        first = first.AddMonths(shift);
        changingPeriod = true;
        Start.SelectedDate = first;
        End.SelectedDate = first.AddDays(DateTime.DaysInMonth(first.Year, first.Month) - 1);
        changingPeriod = false;
        Refresh();
    }

    private void UpdateNote(DateOnly start, DateOnly end)
    {
        var next = Continuous.IsChecked == true ? DraftService.AccountingNote(start, end) : null;
        if (next == automaticNote) return;
        if (automaticNote is null)
        {
            if (string.IsNullOrWhiteSpace(Notes.Text)) Notes.Text = next;
        }
        else if (Notes.Text == automaticNote) Notes.Text = next;
        else if (Notes.Text.StartsWith(automaticNote + Environment.NewLine, StringComparison.Ordinal))
        {
            var rest = Notes.Text[(automaticNote.Length + Environment.NewLine.Length)..];
            Notes.Text = next is null ? rest : next + Environment.NewLine + rest;
        }
        automaticNote = next;
    }

    private void QueueRefresh() => Dispatcher.InvokeAsync(() => Refresh());

    private DraftEdit? Refresh()
    {
        Totals.Text = "";
        DateWarning.Text = "";
        Performance.IsEnabled = Continuous.IsChecked != true;
        if (Issue.SelectedDate is not DateTime issue || Due.SelectedDate is not DateTime due ||
            Start.SelectedDate is not DateTime start || End.SelectedDate is not DateTime end || start > end)
            return Fail("Ellenőrizd a dátumokat.");
        UpdateNote(DateOnly.FromDateTime(start), DateOnly.FromDateTime(end));
        if (Continuous.IsChecked == true)
        {
            Performance.SelectedDate = due;
            var suggested = DraftService.Performance(DateOnly.FromDateTime(issue),
                DateOnly.FromDateTime(due), DateOnly.FromDateTime(end));
            if (due > end && suggested != DateOnly.FromDateTime(due))
                DateWarning.Text = $"Ellenőrizd a teljesítést. Az időszakos elszámolás általános szabálya szerint a dátum {suggested:yyyy.MM.dd.} lenne.";
        }
        if (Issuer.SelectedValue is not int company || Payment.SelectedValue is not int payment ||
            Performance.SelectedDate is not DateTime performance) return Fail("Válassz céget, fizetési módot és teljesítési dátumot.");
        var day = DateOnly.FromDateTime(performance);
        var vat = list.VatPeriods.Where(x => x.OwnCompanyId == company && x.EffectiveFrom <= day).MaxBy(x => x.EffectiveFrom);
        if (vat is null) return Fail("A teljesítés napjára nincs beállítva áfastátusz.");
        if (draft.Id == 0 && Buyer.SelectedValue is not int) return Fail("Válassz vevőt.");
        if (inputs.Count == 0) return Fail("Adj hozzá legalább egy tételt.");
        var edits = new List<DraftEditLine>();
        decimal gross = 0, net = 0;
        foreach (var input in inputs)
        {
            if (!input.TryRead(out var line)) return Fail("Ellenőrizd a mennyiséget és az egységárat.");
            var amount = decimal.Round(line.Price * line.Quantity, 2, MidpointRounding.AwayFromZero);
            if (amount is <= 0 or >= 1000000000000000000m) return Fail("Érvénytelen sorösszeg.");
            var code = vat.IsExempt ? "AAM" : line.Vat;
            input.Display(code + "\n" + amount.ToString("N2", Hu) + " Ft");
            gross += amount;
            net += DraftService.Net(amount, code);
            edits.Add(line);
        }
        Totals.Text = string.Format(Hu, "Nettó {0:N2} Ft     Áfa {1:N2} Ft     Bruttó {2:N2} Ft", net, gross-net, gross);
        Feedback.Text = "";
        return new(company, payment, DateOnly.FromDateTime(issue), DateOnly.FromDateTime(due),
            DateOnly.FromDateTime(start), DateOnly.FromDateTime(end), Continuous.IsChecked == true, day, Notes.Text, edits.ToArray(), Buyer.SelectedValue as int?);
    }

    private DraftEdit? Fail(string message)
    {
        Feedback.Text = message;
        foreach (var input in inputs) input.Display("–");
        return null;
    }

    private void AddManual(object sender, RoutedEventArgs e)
    {
        inputs.Add(new LineInput(new DraftLine { Quantity = 1, Unit = "db", DefaultVat = "27" }));
        Refresh();
    }

    private void AddService(object sender, RoutedEventArgs e)
    {
        if (Templates.SelectedItem is not ServiceItem item) { Feedback.Text = "Válassz eseti szolgáltatást."; return; }
        inputs.Add(new LineInput(new DraftLine { Name = item.Name, Quantity = 1, Unit = item.Unit ?? "",
            Price = item.Price ?? 0, DefaultVat = item.VatCode ?? "27" }));
        Refresh();
    }

    private void RemoveLine(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: LineInput input }) return;
        inputs.Remove(input);
        Refresh();
    }
    private async void Save(object sender, RoutedEventArgs e)
    {
        if (saving || Refresh() is not { } edit) return;
        saving = true;
        IsEnabled = false;
        try
        {
            var response = await service.ChangeAsync(draft, edit);
            if (!response.IsSuccess) { Feedback.Text = response.Message; return; }
            saving = false;
            DialogResult = true;
        }
        finally { saving = false; IsEnabled = true; }
    }

    public sealed class LineInput(DraftLine source) : INotifyPropertyChanged
    {
        public string? Notes { get; set; } = source.Notes;
        public string Name { get; set; } = source.Name;
        public string Unit { get; set; } = source.Unit;
        public string Quantity { get; set; } = source.Quantity.ToString("0.######", Hu);
        public string Price { get; set; } = source.Price.ToString("0.##", Hu);
        public string Vat { get; set; } = source.DefaultVat;
        public string[] Codes { get; } = ["27", "18", "5", "0", "TAM"];
        public string Intervals => source.Intervals;
        public string Amount { get; private set; } = "";
        public event PropertyChangedEventHandler? PropertyChanged;
        public void Display(string amount)
        {
            Amount = amount;
            PropertyChanged?.Invoke(this, new(nameof(Amount)));
        }

        private static bool Number(string value, out decimal result) =>
            decimal.TryParse(value.Replace(" ", "").Replace(".", ","), NumberStyles.AllowDecimalPoint, Hu, out result);

        public bool TryRead(out DraftEditLine line)
        {
            line = null!;
            if (!Number(Quantity, out var quantity) || !Number(Price, out var price) ||
                quantity is <= 0 or >= 1000000000000m || price is <= 0 or >= 10000000000000000m ||
                decimal.Round(quantity, 6) != quantity || decimal.Round(price, 2) != price || !Codes.Contains(Vat)) return false;
            line = new(source.Id, Name, quantity, Unit, price, Vat, Notes);
            return true;
        }
    }
}
