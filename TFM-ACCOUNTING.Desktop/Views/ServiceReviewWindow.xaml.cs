using System.Windows;
using System.Windows.Controls;
using TFM_ACCOUNTING.Business.Services;

namespace TFM_ACCOUNTING.Desktop.Views;

public partial class ServiceReviewWindow : Window
{
    private readonly ServiceProposal[] proposals;
    private bool loading, dirty;
    private ServiceProposal? current;

    public ServiceReviewWindow(string company, ServiceProposal[] items)
    {
        InitializeComponent();
        MaxWidth = SystemParameters.WorkArea.Width;
        MaxHeight = SystemParameters.WorkArea.Height;
        proposals = items;
        Heading.Text = $"{company} • {items.Length} szolgáltatáscsoport";
        Groups.ItemsSource = items;
        Proposed.TextChanged += (_, _) => { if (!loading) dirty = true; };
        Groups.SelectedIndex = 0;
    }

    private void Changed(object sender, SelectionChangedEventArgs e)
    {
        if (loading || e.OriginalSource != Groups || Groups.SelectedItem is not ServiceProposal p) return;
        loading = true;
        try
        {
            if (dirty && !SaveChoice()) { Groups.SelectedItem = current; return; }
            current = p;
            Description.Text = $"{p.Buyer} • {p.Name} • {p.Hint}";
            Info.Text = $"{p.Range}   |   {p.Frequency}   |   Legutóbbi bruttó egységdíj: {p.Price}";
            Sources.ItemsSource = p.Sources;
            Options.ItemsSource = p.Options;
            Options.SelectedItem = p.Decision;
            Proposed.Text = p.ProposedName;
            dirty = false;
        }
        finally { loading = false; }
    }

    private void OptionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!loading) dirty = true;
        Proposed.IsEnabled = Options.SelectedItem is ServiceOption { Label: ServiceRecognition.Create };
    }

    private bool SaveChoice()
    {
        if (current == null || Options.SelectedItem is not ServiceOption choice) return false;
        if (choice.Label == ServiceRecognition.Create && Proposed.Text.Trim().Length is 0 or > 200)
        {
            MessageBox.Show(this, "Adj meg legfeljebb 200 karakteres szolgáltatásnevet.");
            return false;
        }
        if (choice.OtherCompany && choice != current.Decision &&
            MessageBox.Show(this, $"Másik saját cég szolgáltatása: {choice.Label}\nA számla kibocsátója változatlan marad. Jóváhagyod a kapcsolatot?",
                "Eltérő saját cég", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return false;
        current.Decision = choice;
        current.ProposedName = Proposed.Text.Trim();
        dirty = false;
        return true;
    }

    private void Apply(object sender, RoutedEventArgs e)
    {
        if (Groups.SelectedIndex < 0 || !ReferenceEquals(Groups.SelectedItem, current) || !SaveChoice()) return;
        if (Groups.SelectedIndex + 1 < proposals.Length)
        {
            Groups.SelectedIndex++;
            Groups.ScrollIntoView(Groups.SelectedItem);
        }
    }

    private void Accept(object sender, RoutedEventArgs e)
    {
        if (!dirty || SaveChoice()) DialogResult = true;
    }
}

