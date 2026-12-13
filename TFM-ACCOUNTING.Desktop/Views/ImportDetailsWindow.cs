using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using TFM_ACCOUNTING.Business.Services;

namespace TFM_ACCOUNTING.Desktop.Views;

internal sealed class ImportDetailsWindow : Window
{
    internal ImportPartner? Selection { get; private set; }

    internal ImportDetailsWindow(string number, ImportInvoice invoice, string link, ImportPartner[] partners)
    {
        Title = "Számla részletei • " + number;
        Width = Math.Min(1120, SystemParameters.WorkArea.Width);
        Height = Math.Min(720, SystemParameters.WorkArea.Height);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new DockPanel { Margin = new Thickness(22) };
        Content = panel;
        var header = new StackPanel();
        DockPanel.SetDock(header, Dock.Top);
        panel.Children.Add(header);
        void Add(string text, int size = 14) => header.Children.Add(new TextBlock
        {
            Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,6)
        });
        Add($"{invoice.Type}   {number}   •   {invoice.Amount}", 22);
        Add($"Hivatkozott számla: {link}");
        Add($"{invoice.Buyer}   •   {invoice.Tax}   •   {invoice.Address}", 16);
        Add($"Partner: {invoice.Match}   {invoice.Partner?.Label}");
        if (invoice.Partner == null || invoice.Match == "Kézzel kiválasztva")
        {
            var bar = new DockPanel { Margin = new Thickness(0,2,0,12) };
            var chooser = new ComboBox { ItemsSource = partners.Where(p => p.Active).ToArray(),
                DisplayMemberPath = nameof(ImportPartner.Label), SelectedItem = invoice.Partner,
                IsTextSearchEnabled = true, Margin = new Thickness(0,0,10,0) };
            var select = new Button { Content = "Partner kiválasztása az előnézetben", IsEnabled = false };
            chooser.SelectionChanged += (_, _) => select.IsEnabled = chooser.SelectedItem != null;
            select.Click += (_, _) =>
            {
                Selection = chooser.SelectedItem as ImportPartner;
                DialogResult = true;
            };
            DockPanel.SetDock(select, Dock.Right);
            bar.Children.Add(select);
            bar.Children.Add(chooser);
            header.Children.Add(bar);
        }
        Add($"Kelt: {invoice.Issue:yyyy.MM.dd.}    Teljesítés: {invoice.Performance:yyyy.MM.dd.}    Fizetési határidő: {invoice.Due:yyyy.MM.dd.}    {invoice.Payment}");
        Add($"Nettó: {invoice.Net:N2}    Áfa: {invoice.Vat:N2}    Bruttó: {invoice.Amount}", 16);
        if (invoice.Note.Length > 0) header.Children.Add(new ScrollViewer { MaxHeight = 75,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new TextBlock
            { Text = invoice.Note, TextWrapping = TextWrapping.Wrap } });
        var grid = new DataGrid { ItemsSource = invoice.Lines, AutoGenerateColumns = false, IsReadOnly = true,
            Margin = new Thickness(0,12,0,0), Language = System.Windows.Markup.XmlLanguage.GetLanguage("hu-HU") };
        void Column(string title, string prop, int width) => grid.Columns.Add(new DataGridTextColumn
            { Header = title, Binding = new Binding(prop), Width = width, ElementStyle = new Style(typeof(TextBlock))
                { Setters = { new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap) } } });
        Column("Tétel", "Name", 195);
        Column("Menny.", "Quantity", 76);
        Column("Egység", "Unit", 75);
        Column("Nettó egységár", "UnitPrice", 125);
        Column("Áfakulcs", "VatCode", 82);
        Column("Nettó", "Net", 100);
        Column("Áfa", "Vat", 95);
        Column("Bruttó", "Gross", 105);
        Column("Megjegyzés", "Note", 170);
        grid.RowHeight = double.NaN;
        panel.Children.Add(grid);
    }
}
