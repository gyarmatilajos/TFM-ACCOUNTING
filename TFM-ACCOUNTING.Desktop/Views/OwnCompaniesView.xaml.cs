using System.Windows;
using System.Windows.Controls;
using TFM_ACCOUNTING.Business.OwnCompanies;
using TFM_ACCOUNTING.Desktop.ViewModels;

namespace TFM_ACCOUNTING.Desktop.Views;

public partial class OwnCompaniesView : UserControl
{
    public OwnCompaniesView() => InitializeComponent();
    public CompanyBillingService? Billing { get; set; }

    private void OpenBilling(object sender, RoutedEventArgs e)
    {
        if (Billing is null || DataContext is not OwnCompaniesViewModel model) return;
        if (model.IsDirty || model.SavedCompany is not { } company)
        {
            MessageBox.Show(Window.GetWindow(this), "Előbb válassz ki egy céget, vagy mentsd a módosításokat.",
                "Számlázási beállítások");
            return;
        }
        new CompanyBillingWindow(Billing, company) { Owner = Window.GetWindow(this) }.ShowDialog();
    }
}
