using System.IO;
using System.Text.RegularExpressions;
using TFM_ACCOUNTING.Business.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using TFM_ACCOUNTING.Data;
using TFM_ACCOUNTING.Data.Entities;
using TFM_ACCOUNTING.Business.Common;
using TFM_ACCOUNTING.Business.Attachments;
using TFM_ACCOUNTING.Business.Settings;
using TFM_ACCOUNTING.Desktop.ViewModels;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

using var modelDb = new AccountingDbContext(new DbContextOptionsBuilder<AccountingDbContext>()
    .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=TFM_ModelVerification;Trusted_Connection=True").Options);
var entities = modelDb.Model.GetEntityTypes().ToArray();
Check(entities.Length == 19, "Expected nineteen entities including VAT history.");
Check(entities.All(x => x.FindProperty("RowVersion") is { IsConcurrencyToken: true }), "Missing concurrency protection.");
Check(entities.SelectMany(x => x.GetForeignKeys()).All(x => x.DeleteBehavior == DeleteBehavior.Restrict), "Unexpected cascade delete.");
Check(entities.SelectMany(x => x.GetProperties()).All(x => !x.IsShadowProperty() && !x.ClrType.IsEnum), "Unexpected shadow/enum property.");
foreach (var type in new[] { typeof(OwnCompany), typeof(Partner) })
{
    var entity = modelDb.Model.FindEntityType(type)!;
    Check(!entity.FindProperty("TaxNumber")!.IsNullable, "Tax number must be required.");
    Check(entity.GetIndexes().Any(x => x.IsUnique && x.Properties.Select(p => p.Name).SequenceEqual(new[] { "TaxNumber" })), "Missing unique tax number.");
    Check(entity.FindProperty("ShortName")!.IsNullable, "Short name should be optional.");
}
var designModel = modelDb.GetService<IDesignTimeModel>().Model;
foreach (var type in new[] { typeof(PartnerType), typeof(ObligationType), typeof(InvoiceType), typeof(PaymentMethod), typeof(SettlementType) })
{
    var entity = designModel.FindEntityType(type)!;
    Check(entity.GetSeedData().Any(), "Lookup seed data missing.");
    foreach (var field in new[] { "Code", "Name" })
        Check(entity.GetIndexes().Any(x => x.IsUnique && x.Properties.Count == 1 && x.Properties[0].Name == field), "Lookup uniqueness missing.");
}
var invoice = modelDb.Model.FindEntityType(typeof(InvoiceDetails))!;
Check(invoice.GetIndexes().Any(x => x.IsUnique && x.Properties.Select(p => p.Name).SequenceEqual(new[] { "OwnCompanyId", "PartnerId", "InvoiceNumber" })), "Missing invoice uniqueness.");
var sql = modelDb.Database.GenerateCreateScript();
Check(Regex.Matches(sql, "CREATE TABLE").Count == 19, "Expected nineteen SQL tables.");
Check(!sql.Contains("[ObligationType] IN") && !sql.Contains("[SettlementType] ="), "Hardcoded enum constraints remain.");
Directory.CreateDirectory("docs");
File.WriteAllText("docs/database-schema.sql", sql);

var company = new OwnCompany { Name = " Minta Kft. ", TaxNumber = " BELSO-000001 " };
modelDb.OwnCompanies.Add(company);
var before = DateTime.UtcNow;
try { await modelDb.SaveChangesAsync(new CancellationToken(true)); }
catch (OperationCanceledException) { }
Check(company.Name == "Minta Kft." && company.TaxNumber == "BELSO-000001", "Whitespace normalization failed.");
Check(company.CreatedAtUtc >= before && company.CreatedAtUtc == company.UpdatedAtUtc, "Audit timestamp failed.");
Check(Response<int>.Success(42) is { IsSuccess: true, Data: 42, ErrorCode: null }, "Invalid success response.");
Check(Response<int>.Failure(ErrorCode.ConcurrencyConflict, "Módosult.").ErrorCode == ErrorCode.ConcurrencyConflict, "Invalid failure response.");
var errors = new List<ValidationError> { new("Name", "Kötelező.") };
var invalid = Response<int>.Invalid(errors);
errors.Clear();
Check(!invalid.IsSuccess && invalid.ValidationErrors.Count == 1, "Validation errors were not copied.");
foreach (var extension in new[] { "pdf", "jpg", "jpeg", "png", "doc", "docx", "xls", "xlsx", "csv" })
    Check(AttachmentFileTypes.TryGetContentType("sample." + extension.ToUpperInvariant(), out _), "Missing attachment type: " + extension);
Check(!AttachmentFileTypes.TryGetContentType("sample.exe", out _), "Unexpected attachment type accepted.");
var template = new ServiceItem("Járőrözés");
Check(template.ValidationError() == null && template.InvoiceText == template.Name &&
    (template with { PartnerId = 1 }).ValidationError() != null, "Invalid ad hoc service rules.");
var november = new DateOnly(2026, 11, 1);
var regular = new ServiceItem("Porta", true, InvoiceName: "Portaszolgálat", PartnerId: 1, CompanyId: 1,
    Unit: "hó", VatCode: "27", Daily: false, SuggestionDay: 25, PaymentDays: 8, Continuous: true,
    Rates: [new(november, 1500000), new(november.AddMonths(1), 1600000)],
    Periods: [new(november, november.AddDays(9)), new(november.AddDays(20), null)]);
Check(regular.ValidationError() == null && regular.MonthlyGross(november) == 1000000 &&
    regular.MonthlyGross(november.AddMonths(1)) == 1600000 && !regular.DueForSuggestion(november.AddDays(23))
    && regular.DueForSuggestion(november.AddDays(24)), "Proration or rate history failed.");
var daily = regular with { Daily = true, Rates = [new(november, 40000)], SuggestionDay = 31 };
Check(daily.MonthlyGross(new(2028,2,1)) == 1160000 && daily.DueForSuggestion(new(2028,2,29)) &&
    (daily with { Periods = [new(november,null), new(november.AddDays(1),null)] }).ValidationError() != null,
    "Leap month or overlap validation failed.");
var monthlyData = new CatalogData([new(1, "Cég")], [new(1, "Vevő"), new(2, "Másik")],
    [regular, daily with { Unit = "nap", PartnerId = 2 }, template, regular with { IsActive = false }]);
var proposals = MonthlySuggestion.Build(monthlyData, november, november.AddDays(24));
Check(proposals.Length == 2 && proposals[0] is { Prorated: true, Upcoming: false, Gross: 1000000, Quantity: "20/30 hó" }
    && proposals[0].Intervals.Contains(Environment.NewLine) && proposals[1] is { Upcoming: true, Gross: 800000 }
    && proposals[1].AvailableFrom == november.AddDays(29), "Monthly proposal timing, periods or totals failed.");
Check(MonthlySuggestion.Build(monthlyData, november.AddMonths(-1), november).Length == 0 &&
    MonthlySuggestion.Build(monthlyData, november, november.AddMonths(1)).All(x => !x.Upcoming), "Past month failed.");
var endOfMonth = november.AddDays(29);
Check(DraftService.Performance(november.AddDays(24), november.AddDays(32), endOfMonth) == november.AddDays(32)
    && DraftService.Performance(november, november.AddDays(8), endOfMonth) == november
    && DraftService.Performance(november, endOfMonth.AddDays(90), endOfMonth) == endOfMonth.AddDays(60)
    && DraftService.Performance(november, endOfMonth, endOfMonth) == endOfMonth, "Draft dates failed.");
Check(!DraftService.Compatible(proposals) && DraftService.Compatible([proposals[0], proposals[1] with { Buyer = proposals[0].Buyer }])
    && DraftService.Net(127000, "27") == 100000 && DraftService.Net(127000, "AAM") == 127000, "Draft VAT or merge failed.");
Check(modelDb.Model.FindEntityType(typeof(DraftLine))!.GetIndexes().Any(i => i.IsUnique &&
    i.Properties.Select(p => p.Name).SequenceEqual(new[] { "ServiceId", "SourceMonth" })), "Duplicate draft protection missing.");
var noDbFactory = new SettingsServiceFactory(new RejectingFactory());
foreach (var group in SettingsCatalog.Groups)
{
    var service = noDbFactory.Create(group.Key);
    var empty = await service.SaveAsync(new(null, " ", null, true, group.Behaviors.FirstOrDefault()?.Key));
    Check(empty.ErrorCode == ErrorCode.Validation, "Empty name did not fail before accessing database.");
    var oversized = await service.SaveAsync(new(null, "Valid", new string('x', 2001), true, group.Behaviors.FirstOrDefault()?.Key));
    Check(oversized.ErrorCode == ErrorCode.Validation, "Notes length was not checked.");
    if (group.Behaviors.Count > 0)
        Check((await service.SaveAsync(new(null, "Valid", null, true, "invalid"))).ErrorCode == ErrorCode.Validation, "Invalid behavior accepted.");
}
var offlineVm = new SettingsViewModel(_ => null);
await offlineVm.InitializeAsync();
Check(!offlineVm.IsBusy && offlineVm.Message.Contains("Nincs beállított"), "Missing connection was not handled in UI.");
Check(offlineVm.Groups.Count == 6, "Expected six settings sections.");
await OwnCompanyChecks.ValidateWithoutDatabaseAsync(new RejectingFactory());
await PartnerChecks.ValidateWithoutDatabaseAsync(new RejectingFactory());
Exception? renderError = null;
var renderThread = new Thread(() =>
{
    try
    {
        var application = new Application
        {
            Resources = new ResourceDictionary
            {
                Source = new Uri("/TFM-ACCOUNTING.Desktop;component/Themes/Accounting.xaml", UriKind.Relative)
            }
        };
        var viewModel = new SettingsViewModel(_ => new PreviewService());
        viewModel.SelectedGroup = SettingsCatalog.Groups.Single(x => x.Key == "obligation-types");
        Check(viewModel.Items.Count == 4, "Settings group switching did not reload rows.");
        viewModel.SelectedItem = viewModel.Items[2];
        Check(!viewModel.CanChooseBehavior && viewModel.BehaviorKey == "period", "Existing behavior was editable in UI.");
        var content = new TFM_ACCOUNTING.Desktop.Views.SettingsView { DataContext = viewModel };
        content.Measure(new Size(1220, 720));
        content.Arrange(new Rect(0, 0, 1220, 720));
        content.UpdateLayout();
        var bitmap = new RenderTargetBitmap(1220, 720, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory("obj/ModelVerification");
        using var file = File.Create("obj/ModelVerification/settings-preview.png");
        png.Save(file);
        OwnCompanyChecks.RenderPreview();
        PartnerChecks.RenderPreview();
        var monthly = new TFM_ACCOUNTING.Desktop.Views.MonthlyView();
        var example = regular with { Rates = [new(new DateOnly(2000,1,1), 123000)], SuggestionDay = 1,
            Periods = [new(new DateOnly(2000,1,1), null)] };
        monthly.Display(monthlyData with { Items = [example, example with { PartnerId = 2 }] });
        monthly.Measure(new Size(1000,680));
        monthly.Arrange(new Rect(0,0,1000,680));
        monthly.UpdateLayout();
        var monthlyRows = (System.Windows.Controls.DataGrid)monthly.FindName("Rows");
        static System.Windows.Controls.CheckBox? FindBox(DependencyObject parent)
        {
            if (parent is System.Windows.Controls.CheckBox box) return box;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                if (FindBox(VisualTreeHelper.GetChild(parent, i)) is { } found) return found;
            return null;
        }
        void ClickBox(int index)
        {
            var row = monthlyRows.ItemContainerGenerator.ContainerFromIndex(index);
            var box = FindBox(row) ?? throw new Exception("Missing suggestion checkbox");
            box.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                Environment.TickCount, System.Windows.Input.MouseButton.Left)
                { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseDownEvent });
            monthly.UpdateLayout();
        }
        ClickBox(0);
        ClickBox(1);
        Check(monthlyRows.SelectedItems.Count == 2, "Checkbox lost previous row.");
        ClickBox(0);
        Check(monthlyRows.SelectedItems.Count == 1 && monthlyRows.SelectedItem == monthlyRows.Items[1], "Checkbox deselection failed.");
        monthlyRows.SelectAll();
        Check(((System.Windows.Controls.Button)monthly.FindName("Separate")).IsEnabled &&
            !((System.Windows.Controls.Button)monthly.FindName("Merge")).IsEnabled, "Incorrect draft actions.");
        {
        var basis = new InvoiceDraft { Id = 900, InvoiceNumber = "TEST-900", OwnCompanyId = 1,
            Lines = [new DraftLine { Name = "Porta", Unit = "nap", Price = 40000, Quantity = 30,
                VatCode = "AAM", Net = 1200000, Gross = 1200000 }] };
        var firstChange = InvoiceCorrection.Start(basis, [basis], new DateOnly(2026,12,10));
        Check(InvoiceCorrection.Difference(basis, firstChange).Count == 0, "Unchanged invoice");
        var changed = firstChange.Lines.Single();
        changed.Quantity = 28;
        changed.Net = changed.Gross = 1120000;
        Check(InvoiceCorrection.Difference(basis, firstChange).Single() is { Quantity: -2, Gross: -80000 }, "Negative difference");
        firstChange.InvoiceNumber = "TEST-901";
        firstChange.Id = 901;
        basis.ReversalState = "Corrected";
        var secondChange = InvoiceCorrection.Start(basis, [basis, firstChange], new DateOnly(2026,12,11));
        Check(secondChange.PreviousInvoiceId == 901 && secondChange.CorrectionOf == "TEST-900", "Correction chain");
        var revised = secondChange.Lines.Single();
        revised.Name = "Takarítás";
        var swap = InvoiceCorrection.Difference(firstChange, secondChange);
        Check(swap.Count == 2 && swap[0].Quantity == -28 && swap.Sum(x => x.Gross) == 0, "Zero correction");
        var correctionXml = InvoiceIssuingService.BuildXml(secondChange, new Partner { Name = "Teszt", TaxNumber = "12345678-1-42",
            PostalCode = "1111", City = "Budapest", AddressLine = "Utca 1." }, new CompanyInvoiceSettings {
                Prefix = "P", BankName = "Bank", BankAccount = "11111111-22222222" }, "Átutalás", "TFM-test", swap);
        Check(correctionXml.Descendants().Single(e => e.Name.LocalName == "helyesbitoszamla").Value == "true" &&
            correctionXml.Descendants().Single(e => e.Name.LocalName == "helyesbitettSzamlaszam").Value == "TEST-900" &&
            correctionXml.Descendants().Count(e => e.Name.LocalName == "tetel") == 2, "Correction XML");
        if (File.Exists("obj/invoice.xsd"))
        {
            var schema = new System.Xml.Schema.XmlSchemaSet();
            schema.Add("http://www.szamlazz.hu/xmlszamla", "obj/invoice.xsd");
            System.Xml.Schema.Extensions.Validate(new System.Xml.Linq.XDocument(correctionXml), schema,
                (_, e) => throw new Exception(e.Message));
        }
        revised.Name = "Porta";
        revised.Quantity = 29;
        revised.Net = revised.Gross = 1160000;
        Check(InvoiceCorrection.Difference(firstChange, secondChange).Single().Gross == 40000, "Positive difference");
        }
        var copySource = new InvoiceDraft { Id = 42, InvoiceNumber = "TEST-42", ExternalId = "old", PdfPath = "old.pdf",
            ReversalState = "Done", Continuous = true, PeriodStart = november, PeriodEnd = endOfMonth,
            OwnCompanyId = 2, PartnerId = 3, PaymentMethodId = 4, Notes = "Fej",
            Lines = [new DraftLine { Id = 7, ServiceId = 8, Price = 40000, Quantity = 30, Notes = "Sor" }] };
        var copiedInvoice = DraftService.CopyInvoice(copySource, endOfMonth);
        Check(copiedInvoice.Id == 0 && copiedInvoice.ExternalId == null && copiedInvoice.InvoiceNumber == null &&
            copiedInvoice.PdfPath == null && copiedInvoice.ReversalState == null && copiedInvoice.Notes == "Fej" &&
            copiedInvoice.OwnCompanyId == 2 && copiedInvoice.PartnerId == 3 && copiedInvoice.PaymentMethodId == 4 &&
            copiedInvoice.DueDate == endOfMonth.AddDays(8) && copiedInvoice.PerformanceDate == copiedInvoice.DueDate &&
            copiedInvoice.Lines.Single() is { Id: 0, ServiceId: null, Price: 40000, Quantity: 30, Notes: "Sor" } &&
            copySource.Lines.Single().ServiceId == 8, "Incorrect invoice copy.");
        var sampleDraft = new InvoiceDraft { OwnCompanyId = 1, PartnerId = 1, PaymentMethodId = 1,
            PeriodStart = november, PeriodEnd = endOfMonth, IssueDate = november.AddDays(24),
            DueDate = november.AddDays(32), Continuous = true, Lines = [new DraftLine {
                Name = "Porta", Unit = "hó", Price = 127000, Quantity = 1, DefaultVat = "27" }] };
        var draftWindow = new TFM_ACCOUNTING.Desktop.Views.DraftEditor(new DraftService(new RejectingFactory()),
            sampleDraft, monthlyData, new([sampleDraft], [new(1,"Átutalás")], [new() { OwnCompanyId = 1, EffectiveFrom = november }]));
        draftWindow.Measure(new Size(1020,730));
        draftWindow.Arrange(new Rect(0,0,1020,730));
        draftWindow.UpdateLayout();
        Check(((System.Windows.Controls.DatePicker)draftWindow.FindName("Performance")).SelectedDate ==
            november.AddDays(32).ToDateTime(TimeOnly.MinValue), "Draft editor performance date failed.");
        var noteBox = (System.Windows.Controls.TextBox)draftWindow.FindName("Notes");
        Check(noteBox.Text == "Számviteli teljesítés 2026 november", "Initial accounting note failed.");
        noteBox.AppendText(Environment.NewLine + "Kézi szöveg");
        ((System.Windows.Controls.DatePicker)draftWindow.FindName("Start")).SelectedDate = new DateTime(2026,12,1);
        ((System.Windows.Controls.DatePicker)draftWindow.FindName("End")).SelectedDate = new DateTime(2026,12,31);
        Check(noteBox.Text == "Számviteli teljesítés 2026 december" + Environment.NewLine + "Kézi szöveg", "Period change lost note.");
        var duePicker = (System.Windows.Controls.DatePicker)draftWindow.FindName("Due");
        duePicker.SelectedDate = new DateTime(2026, 12, 10);
        Check(((System.Windows.Controls.DatePicker)draftWindow.FindName("Performance")).SelectedDate == duePicker.SelectedDate,
            "Continuous date did not follow deadline.");
        Check(string.IsNullOrEmpty(((System.Windows.Controls.TextBlock)draftWindow.FindName("DateWarning")).Text),
            "Unexpected issue date warning.");
        var lineInput = new TFM_ACCOUNTING.Desktop.Views.DraftEditor.LineInput(sampleDraft.Lines.Single()) { Notes = "Sor" };
        Check(lineInput.TryRead(out var editedLine) && editedLine.Notes == "Sor", "Line note missing.");
        var xmlDraft = new InvoiceDraft { IssueDate = november, DueDate = endOfMonth,
            PerformanceDate = endOfMonth, PeriodStart = november, PeriodEnd = endOfMonth, Continuous = true,
            Notes = "Fejmegjegyzés", Lines = [new DraftLine { Name = "Takarítás", Quantity = 1, Price = 127000,
                Net = 100000, Gross = 127000, VatCode = "27", Unit = "hó", Notes = "Tételmegjegyzés" }] };
        var agentXml = InvoiceIssuingService.BuildXml(xmlDraft, new Partner { Name = "Teszt", TaxNumber = "12345678-1-42",
            PostalCode = "1111", City = "Budapest", AddressLine = "Utca 1." }, new CompanyInvoiceSettings {
                Prefix = "P", BankName = "Bank", BankAccount = "11111111-22222222" }, "Átutalás", "TFM-test");
        Check(agentXml.Descendants().Any(e => e.Name.LocalName == "szamlaKulsoAzon" && e.Value == "TFM-test") &&
            agentXml.Descendants().Count(e => e.Name.LocalName == "megjegyzes") == 2 &&
            agentXml.Descendants().Single(e => e.Name.LocalName == "eszamla").Value == "false" &&
            InvoiceIssuingService.FilePart(" Átrium / teszt ", 100) == "Átrium _ teszt", "Agent XML or filename failed.");
        if (File.Exists("obj/invoice.xsd"))
        {
            var schemas = new System.Xml.Schema.XmlSchemaSet();
            schemas.Add("http://www.szamlazz.hu/xmlszamla", "obj/invoice.xsd");
            System.Xml.Schema.Extensions.Validate(new System.Xml.Linq.XDocument(agentXml), schemas,
                (_, e) => throw new Exception(e.Message));
        }
        draftWindow.Close();
        Check(monthlyRows.Items.Count == 2, "Monthly list not populated.");
        ((System.Windows.Controls.ComboBox)monthly.FindName("Buyer")).SelectedValue = 2;
        Check(monthlyRows.Items.Count == 1 && ((MonthlySuggestion)monthlyRows.Items[0]).Buyer.Id == 2, "Buyer filter failed.");
        var nextMonth = (System.Windows.Controls.Button)monthly.FindName("Next");
        nextMonth.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(monthlyRows.Items.Count == 0, "Future item visible without preview.");
        var previewToggle = (System.Windows.Controls.CheckBox)monthly.FindName("Preview");
        previewToggle.IsChecked = true;
        previewToggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(monthlyRows.Items.Count == 1, "Upcoming preview failed.");
        var catalog = new TFM_ACCOUNTING.Desktop.Views.CatalogView();
        var kind = (System.Windows.Controls.ComboBox)catalog.FindName("Kind");
        Check(((FrameworkElement)catalog.FindName("Regular")).Visibility == Visibility.Collapsed, "Ad hoc fields incorrect.");
        kind.SelectedIndex = 1;
        catalog.Measure(new Size(1200,800));
        catalog.Arrange(new Rect(0,0,1200,800));
        catalog.UpdateLayout();
        Check(((FrameworkElement)catalog.FindName("Regular")).Visibility == Visibility.Visible, "Recurring fields hidden.");
        var window = new TFM_ACCOUNTING.Desktop.MainWindow();
        var shell = (FrameworkElement)window.Content;
        var obligations = (TFM_ACCOUNTING.Desktop.Views.ObligationsView)window.FindName("ObligationsView");
        var grid = (System.Windows.Controls.DataGrid)obligations.FindName("Rows");
        var primaryFilters = (System.Windows.Controls.Panel)obligations.FindName("PrimaryFilters");
        foreach (var (index, name) in new[] { (0, "Összes cég"), (1, "Összes partner") })
        {
            var combo = (System.Windows.Controls.ComboBox)((System.Windows.Controls.Panel)primaryFilters.Children[index]).Children[1];
            combo.ItemsSource = new[] { name };
            combo.SelectedIndex = 0;
        }
        var overdue = new TFM_ACCOUNTING.Business.Obligations.ObligationRow(
            1, "Minta Kft.", "Partner Kft.", "Számla", "Lejárt tétel", "TESZT-1",
            DateOnly.FromDateTime(DateTime.Today.AddDays(-1)), 1000m, 0m, false, false);
        var today = DateOnly.FromDateTime(DateTime.Today);
        grid.ItemsSource = new[]
        {
            overdue with { Partner = "MVM Next Energiakereskedelmi Zrt.", Amount = 320000, HasAttachment = true },
            overdue with { Id = 2, Partner = "Telekom Magyarország Nyrt.", Number = "INV-2026-1042", DueDate = today, Amount = 85000, Settled = 85000, HasAttachment = true },
            overdue with { Id = 3, Partner = "Kovács Anna", Number = null, Type = "Nettó bér", DueDate = today, Amount = 850000 },
            overdue with { Id = 4, Partner = "NAV (Nemzeti Adó- és Vámhivatal)", Number = null, Type = "Járulék", DueDate = today, Amount = 1420000, Settled = 800000 },
            overdue with { Id = 5, Partner = "Iroda Plusz Kft.", Number = "IP-2026-0218", DueDate = today.AddDays(2), Amount = 245000, HasAttachment = true },
            overdue with { Id = 6, Partner = "Nagy Péter", Number = null, Type = "Nettó bér", DueDate = today.AddDays(5), Amount = 760000 },
            overdue with { Id = 7, Partner = "Telekom Magyarország Nyrt.", Number = "INV-2026-1077", DueDate = today.AddDays(5), Amount = 135000, HasAttachment = true }
        };
        grid.SelectedIndex = 4;
        foreach (var (name, text) in new[]
        {
            ("PayableLabel", "2 930 000 Ft"), ("OverdueLabel", "320 000 Ft"), ("DueSoonLabel", "2 610 000 Ft"),
            ("MonthlyPaidLabel", "885 000 Ft"), ("CreditLabel", "Felhasználható jóváírás: 0 Ft"), ("StatusLabel", "1. oldal / 1 · 7 tétel")
        })
            ((System.Windows.Controls.TextBlock)obligations.FindName(name)).Text = text;
        shell.Measure(new Size(1440, 880));
        shell.Arrange(new Rect(0, 0, 1440, 880));
        shell.UpdateLayout();
        shell.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        shell.UpdateLayout();
        var preview = new RenderTargetBitmap(1440, 880, 96, 96, PixelFormats.Pbgra32);
        preview.Render(shell);
        var statusColumn = grid.Columns.Single(x => x.Header is string header && header == "Állapot");
        var cell = statusColumn.GetCellContent(grid.Items[0]) as System.Windows.Controls.ContentPresenter;
        Check(cell?.ContentTemplate.FindName("StateText", cell) is System.Windows.Controls.TextBlock { Text: "Lejárt" },
            "Overdue badge did not render for a populated row.");
        var previewEncoder = new PngBitmapEncoder();
        previewEncoder.Frames.Add(BitmapFrame.Create(preview));
        using var previewFile = File.Create("obj/ModelVerification/obligations-preview.png");
        previewEncoder.Save(previewFile);
    }
    catch (Exception ex) { renderError = ex; }
});
renderThread.SetApartmentState(ApartmentState.STA);
renderThread.Start();
renderThread.Join();
if (renderError is not null) throw new Exception("WPF rendering failed.", renderError);
Console.WriteLine("PASS: nineteen-table SQL model, drafts, service catalog, VAT history and invoice issuer validation, seeds, foreign keys, uniqueness, rowversions, response, validation, settings navigation, attachment types.");

if (!args.Contains("--integration")) return;

// A fresh, randomly named LocalDB database is used; no configured application database is read or modified.
var testDatabase = "TFM_SettingsVerification_" + Guid.NewGuid().ToString("N");
var options = new DbContextOptionsBuilder<AccountingDbContext>()
    .UseSqlServer($"Server=(localdb)\\MSSQLLocalDB;Database={testDatabase};Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=20").Options;
var factory = new PooledDbContextFactory<AccountingDbContext>(options);
await using var setup = await factory.CreateDbContextAsync();
try
{
    await setup.Database.MigrateAsync();
    var services = new SettingsServiceFactory(factory);
    foreach (var group in SettingsCatalog.Groups)
    {
        var service = services.Create(group.Key);
        var initial = await service.ListAsync();
        Check(initial.IsSuccess, group.Key + ": list failed: " + initial.Message);
        var behavior = group.Behaviors.FirstOrDefault()?.Key;
        var created = await service.SaveAsync(new(null, " Teszt bejegyzés ", " Megjegyzés ", true, behavior));
        Check(created.IsSuccess && created.Data is { Name: "Teszt bejegyzés", Notes: "Megjegyzés", RowVersion.Length: 8 }, group.Key + ": create failed: " + created.Message);
        var item = created.Data!;
        Check((await service.SaveAsync(new(null, "teszt bejegyzés", null, true, behavior))).ErrorCode == ErrorCode.Duplicate, "Case-insensitive duplicate not rejected.");
        var renamed = await service.SaveAsync(new(item.Id, "Átnevezett bejegyzés", null, true, behavior, item.RowVersion));
        Check(renamed.IsSuccess && renamed.Data!.Code == item.Code && renamed.Data.BehaviorKey == behavior, "Rename changed stable identity/behavior.");
        Check((await service.SaveAsync(new(item.Id, "Elavult módosítás", null, true, behavior, item.RowVersion))).ErrorCode == ErrorCode.ConcurrencyConflict, "Stale update was not rejected.");
        var otherBehavior = group.Behaviors.FirstOrDefault(x => x.Key != behavior)?.Key;
        if (otherBehavior is not null)
            Check((await service.SaveAsync(new(item.Id, "Átnevezett bejegyzés", null, true, otherBehavior, renamed.Data!.RowVersion))).ErrorCode == ErrorCode.Validation, "Existing behavior changed.");
        var deactivated = await service.SetActiveAsync(item.Id, false, renamed.Data!.RowVersion);
        Check(deactivated.IsSuccess && !deactivated.Data!.IsActive, "Deactivate failed.");
        Check(!(await service.ListAsync(includeInactive: false)).Data!.Any(x => x.Id == item.Id), "Inactive value was selectable.");
        Check((await service.ListAsync()).Data!.Any(x => x.Id == item.Id), "Inactive value disappeared from settings.");
        Check((await service.SetActiveAsync(item.Id, true, renamed.Data.RowVersion)).ErrorCode == ErrorCode.ConcurrencyConflict, "Stale activation was accepted.");
        Check((await service.SetActiveAsync(item.Id, true, deactivated.Data!.RowVersion)).IsSuccess, "Reactivate failed.");
        Check((await service.ListAsync("Átnevezett")).Data!.Count == 1, "Search failed.");
        Check((await service.SaveAsync(new(int.MaxValue, "Missing", null, true, behavior, new byte[8]))).ErrorCode == ErrorCode.NotFound, "Missing record not reported.");
    }
    // A newly created custom type must be usable through the FK, without enum-range constraints.
    var newPartnerType = (await services.Create("partner-types").SaveAsync(new(null, "Egyedi partner", null, true))).Data!;
    setup.Partners.Add(new Partner { Name = "Teszt partner", TaxNumber = "TEST-001", PartnerTypeId = newPartnerType.Id });
    await setup.SaveChangesAsync();
    var partner = await setup.Partners.Include(x => x.PartnerType).SingleAsync();
    Check(partner.PartnerType.Name == "Egyedi partner", "Custom lookup FK failed.");
    var linkedRename = await services.Create("partner-types").SaveAsync(new(newPartnerType.Id, "Átnevezett egyedi partner", null, true, null, newPartnerType.RowVersion));
    Check(linkedRename.IsSuccess, "Rename of referenced type failed.");
    await setup.Entry(partner.PartnerType).ReloadAsync();
    Check(partner.PartnerType.Name == "Átnevezett egyedi partner", "Referenced type rename was not visible.");
    await OwnCompanyChecks.IntegrationAsync(factory);
    await PartnerChecks.IntegrationAsync(factory);
    await ObligationChecks.RunAsync(factory);
    var catalogService = new ServiceCatalog(factory);
    var choices = (await catalogService.LoadAsync()).Data!;
    var createdItem = (await catalogService.SaveAsync(regular with {
        CompanyId = choices.Companies.First(x => x.Active).Id, PartnerId = choices.Partners.First(x => x.Active).Id })).Data!;
    Check((await catalogService.SaveAsync(template)).IsSuccess, "Ad hoc service creation failed.");
    var changedItem = (await catalogService.SaveAsync(createdItem with {
        Rates = [new(november, 1300000)], Periods = [new(november, null)] })).Data!;
    Check(changedItem.MonthlyGross(november) == 1300000 &&
        (await catalogService.SaveAsync(createdItem)).ErrorCode == ErrorCode.ConcurrencyConflict,
        "Service history update or stale version check failed.");
    var draftService = new DraftService(factory);
    setup.CompanyVatPeriods.Add(new CompanyVatPeriod { OwnCompanyId = changedItem.CompanyId!.Value, EffectiveFrom = november, IsExempt = true });
    await setup.SaveChangesAsync();
    var sources = MonthlySuggestion.Build((await catalogService.LoadAsync()).Data!, november, endOfMonth);
    Check((await draftService.CreateAsync(sources, false)).IsSuccess, "Draft creation failed.");
    Check(!(await draftService.CreateAsync(sources, false)).IsSuccess, "Duplicate draft accepted.");
    var stored = (await draftService.LoadAsync()).Data!.Items.Single();
    Check(stored.Lines.Single().VatCode == "AAM" && (await draftService.ChangeAsync(stored, null)).IsSuccess &&
        (await draftService.CreateAsync(sources, false)).IsSuccess, "Draft release failed.");
    Console.WriteLine("PASS: LocalDB integration for all six groups: create, rename, duplicates, stale versions, behavior protection, deactivate/reactivate, search and custom-type FK.");
}
finally
{
    // Only the generated database can be removed, even if this script is edited or fails partway through.
    Check(Regex.IsMatch(testDatabase, "^TFM_SettingsVerification_[a-f0-9]{32}$"), "Unexpected test database name.");
    await setup.Database.EnsureDeletedAsync();
}

sealed class RejectingFactory : IDbContextFactory<AccountingDbContext>
{
    public AccountingDbContext CreateDbContext() => throw new Exception("Validation unexpectedly accessed the database.");
}

sealed class PreviewService : ISettingsService
{
    public Task<Response<IReadOnlyList<SettingItem>>> ListAsync(string? search = null, bool includeInactive = true, CancellationToken cancellationToken = default)
        => Task.FromResult(Response<IReadOnlyList<SettingItem>>.Success(new[]
        {
            new SettingItem(1, "Bejövő számla", null, true, "INCOMING_INVOICE", "invoice", new byte[8]),
            new SettingItem(2, "Egyéb költség", null, true, "OTHER_EXPENSE", "general", new byte[8]),
            new SettingItem(3, "Nettó bér", "Munkavállalónként és hónaponként rögzített nettó bér.", true, "NET_SALARY", "period", new byte[8]),
            new SettingItem(4, "Járulék / adó", null, true, "TAX_OR_CONTRIBUTION", "period", new byte[8])
        }));
    public Task<Response<SettingItem>> SaveAsync(SaveSettingRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<Response<SettingItem>> SetActiveAsync(int id, bool isActive, byte[] rowVersion, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
