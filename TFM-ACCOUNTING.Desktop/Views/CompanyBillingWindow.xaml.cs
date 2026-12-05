using System.Windows;
using System.Windows.Controls;
using TFM_ACCOUNTING.Business.Common;
using TFM_ACCOUNTING.Business.OwnCompanies;

namespace TFM_ACCOUNTING.Desktop.Views;

public partial class CompanyBillingWindow : Window
{
    private readonly CompanyBillingService service;
    private readonly OwnCompanyDetails company;
    private readonly string target;
    private VatHistory? history;
    private TFM_ACCOUNTING.Data.Entities.CompanyInvoiceSettings? invoiceSettings;

    public CompanyBillingWindow(CompanyBillingService service, OwnCompanyDetails company)
    {
        InitializeComponent();
        this.service = service;
        this.company = company;
        CompanyName.Text = $"{company.Name}  ·  {company.TaxNumber}";
        target = $"TFM Accounting/SzamlaAgent/{AgentVerification.NormalizeTaxNumber(company.TaxNumber)}";
        KeyStatus.Text = WindowsCredentials.Exists(target)
            ? "A Windows-profilban van mentett kulcs. Új kulccsal lecserélheted."
            : "Ebben a Windows-profilban még nincs mentett kulcs ehhez a céghez.";
        Closing += (_, e) => e.Cancel = !Form.IsEnabled;
    }

    private async void LoadHistory(object sender, RoutedEventArgs e)
    {
        await UpdateHistory(() => service.LoadAsync(company), "");
        Form.IsEnabled = false;
        try
        {
            var response = await service.InvoiceSettingsAsync(company);
            invoiceSettings = response.Data;
            if (invoiceSettings == null) { Feedback.Text = response.Message; return; }
            Prefix.Text = invoiceSettings.Prefix;
            BankName.Text = invoiceSettings.BankName;
            BankAccount.Text = invoiceSettings.BankAccount;
        }
        finally { Form.IsEnabled = true; }
    }

    private async void SaveSettings(object sender, RoutedEventArgs e)
    {
        if (invoiceSettings == null) { Feedback.Text = "Nyisd meg újra az ablakot a beállítások betöltéséhez."; return; }
        Form.IsEnabled = false;
        try
        {
            var response = await service.InvoiceSettingsAsync(company, new()
            {
                RowVersion = invoiceSettings.RowVersion, Prefix = Prefix.Text,
                BankName = BankName.Text, BankAccount = BankAccount.Text
            });
            if (response.IsSuccess) invoiceSettings = response.Data;
            Feedback.Text = response.IsSuccess ? "A számlázási adatokat mentettük." : response.Message;
        }
        finally { Form.IsEnabled = true; }
    }

    private async Task UpdateHistory(Func<Task<Response<VatHistory>>> operation, string success)
    {
        Form.IsEnabled = false;
        try
        {
            var result = await operation();
            if (result.Data is not { } data)
            {
                Feedback.Text = result.Message;
                return;
            }
            history = data;
            Periods.SelectedItem = null;
            Periods.ItemsSource = data.Changes;
            Current.Text = "Ma · " + (data.At(DateOnly.FromDateTime(DateTime.Today))?.Label ?? "Nincs beállítva");
            From.SelectedDate = null;
            Mode.SelectedIndex = -1;
            Feedback.Text = success;
        }
        finally { Form.IsEnabled = true; }
    }

    private void SelectPeriod(object sender, SelectionChangedEventArgs e)
    {
        if (Periods.SelectedItem is not VatChange period) return;
        From.SelectedDate = period.EffectiveFrom.ToDateTime(TimeOnly.MinValue);
        Mode.SelectedIndex = period.IsExempt ? 1 : 0;
    }

    private async void SaveVat(object sender, RoutedEventArgs e)
    {
        if (history is null)
        {
            Feedback.Text = "A mentéshez előbb be kell tölteni az áfaelőzményeket. Nyisd meg újra az ablakot.";
            return;
        }
        if (From.SelectedDate is not DateTime date || Mode.SelectedIndex < 0)
        {
            Feedback.Text = "Válassz kezdőnapot és adózási módot.";
            return;
        }
        var from = DateOnly.FromDateTime(date);
        if (history.Changes.Any(x => x.EffectiveFrom == from) &&
            !Confirm($"Felülírod a {date:yyyy.MM.dd.} kezdetű bejegyzést?")) return;
        await UpdateHistory(() => service.SaveAsync(company, history, from, Mode.SelectedIndex == 1),
            "Az áfastátusz mentése sikerült.");
    }

    private async void RemoveVat(object sender, RoutedEventArgs e)
    {
        if (history is null || Periods.SelectedItem is not VatChange period)
        {
            Feedback.Text = "Jelöld ki a törlendő bejegyzést.";
            return;
        }
        if (Confirm($"Törlöd a {period.EffectiveFrom:yyyy.MM.dd.} kezdetű bejegyzést? Ez az érintett időszak besorolását is módosítja."))
            await UpdateHistory(() => service.RemoveAsync(company, history, period), "A bejegyzést töröltük.");
    }

    private bool Confirm(string question) => MessageBox.Show(this, question, Title, MessageBoxButton.YesNo,
        MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private async void Verify(object sender, RoutedEventArgs e)
    {
        Form.IsEnabled = false;
        Feedback.Text = "A kibocsátó ellenőrzése folyamatban…";
        try
        {
            var key = KeyInput.Password.Trim();
            var result = await AgentVerification.VerifyAsync(company.TaxNumber, Invoice.Text, key);
            if (!result.IsSuccess)
            {
                Feedback.Text = result.Message;
                return;
            }
            if (!WindowsCredentials.Save(target, company.TaxNumber, key))
            {
                Feedback.Text = "A kulcs érvényes, de a Windows nem tudta menteni.";
                return;
            }
            KeyInput.Clear();
            KeyStatus.Text = "Ellenőrzött kulcs mentve ebben a Windows-profilban.";
            Feedback.Text = "A számlaszám és a kibocsátó adószáma egyezik.";
        }
        finally { Form.IsEnabled = true; }
    }
}
