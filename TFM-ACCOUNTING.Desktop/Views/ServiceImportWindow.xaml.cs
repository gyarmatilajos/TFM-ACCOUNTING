using System.Windows;
using System.Windows.Controls;
using TFM_ACCOUNTING.Business.Services;

namespace TFM_ACCOUNTING.Desktop.Views;

public partial class ServiceImportWindow : Window
{
    private sealed record Entry(PendingService Group, string Company, string Buyer);
    private readonly List<Entry> entries;
    private readonly CatalogData catalog;
    private readonly ServiceCatalog service;
    public PendingService? Selection { get; private set; }
    public bool Regular { get; private set; }
    private Entry? Current => Groups.SelectedItem as Entry;

    public ServiceImportWindow(ServiceCatalog service, CatalogData catalog, PendingService[] pending, int company)
    {
        InitializeComponent();
        this.service = service;
        this.catalog = catalog;
        MaxWidth = SystemParameters.WorkArea.Width;
        MaxHeight = SystemParameters.WorkArea.Height;
        entries = pending.Select(p => new Entry(p,
            catalog.Companies.FirstOrDefault(x => x.Id == p.Latest.Company)?.Name ?? "—",
            catalog.Partners.FirstOrDefault(x => x.Id == p.Latest.Partner)?.Name ?? "—")).ToList();
        Companies.ItemsSource = new[] { new Choice(0,"Összes cég") }.Concat(catalog.Companies);
        Companies.SelectedValue = company;
        Companies.SelectionChanged += (_, _) => Refresh();
        Existing.SelectionChanged += (_, _) => Link.IsEnabled = Existing.SelectedItem != null;
        Closing += (_, args) => args.Cancel = !IsEnabled;
        Refresh();
    }

    private void Refresh()
    {
        Groups.ItemsSource = entries.Where(x => Companies.SelectedValue is not int id || id == 0 ||
            x.Group.Latest.Company == id).ToArray();
        Groups.SelectedIndex = Groups.Items.Count > 0 ? 0 : -1;
        Display();
    }

    private void SelectGroup(object sender, SelectionChangedEventArgs e) => Display();

    private void Display()
    {
        var group = Current?.Group;
        Sources.ItemsSource = group?.Lines;
        Existing.ItemsSource = null;
        Link.IsEnabled = false;
        Skip.IsEnabled = Single.IsEnabled = Recurring.IsEnabled = group != null;
        if (group == null) { Info.Text = "Nincs feldolgozásra váró tétel a kiválasztott szűréssel."; return; }
        var line = group.Latest;
        var options = catalog.Items.Where(x => x.IsActive && (!x.Recurring || x.PartnerId == line.Partner))
            .Select(x => new { Item = x, Match = new[] { x.Name, x.InvoiceText }.Any(n =>
                string.Equals(n, line.Name, StringComparison.OrdinalIgnoreCase) || string.Equals(n, group.Name, StringComparison.OrdinalIgnoreCase)) })
            .OrderByDescending(x => x.Match).ThenBy(x => x.Item.Name).ToArray();
        Existing.ItemsSource = options.Select(x => new ServiceOption(
            $"{(x.Match ? "✓ " : "")}{x.Item.Name} • {(x.Item.Recurring ? catalog.Companies.FirstOrDefault(c => c.Id == x.Item.CompanyId)?.Name : "Eseti")} (#{x.Item.Id})",
            x.Item.Id, x.Item.Recurring && x.Item.CompanyId != line.Company)).ToArray();
        Info.Text = $"Legutóbbi bruttó egységdíj: {group.UnitPrice:N2} Ft / {line.Unit}. " +
            (options.Any(x => x.Match) ? "Van névegyezés a törzsben. Ellenőrizd a ✓ jelű lehetőségeket." : "Meglévő szolgáltatás is választható.");
    }

    private void Prepare(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        Selection = Current.Group;
        Regular = sender == Recurring;
        DialogResult = true;
    }

    private void SkipGroup(object sender, RoutedEventArgs e) => Resolve(null);
    private void LinkService(object sender, RoutedEventArgs e)
    {
        if (Existing.SelectedItem is ServiceOption option) Resolve(option);
    }

    private async void Resolve(ServiceOption? option)
    {
        if (Current is not { } entry || !IsEnabled) return;
        var question = option == null ? "Kihagyod ezt a csoportot a szolgáltatások importjából?" :
            (option.OtherCompany ? "Másik saját cég szolgáltatása! " : "") + $"Hozzárendeled ehhez: {option.Label}?";
        if (MessageBox.Show(this, $"{entry.Buyer} • {entry.Group.Name} ({entry.Group.Lines.Length} tétel)\n{question}",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        IsEnabled = false;
        try
        {
            var result = await service.ResolveAsync(entry.Group, linkId: option?.ServiceId,
                skip: option == null, allowOtherCompany: option?.OtherCompany == true);
            if (!result.IsSuccess) { Info.Text = result.Message; return; }
            entries.Remove(entry);
            Refresh();
        }
        finally { IsEnabled = true; }
    }
}
