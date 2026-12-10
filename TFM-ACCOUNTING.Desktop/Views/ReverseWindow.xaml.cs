using System.Windows;

namespace TFM_ACCOUNTING.Desktop.Views;

public partial class ReverseWindow : Window
{
    public ReverseWindow()
    {
        InitializeComponent();
        Release.Checked += (_, _) => CopyDraft.IsChecked = false;
        CopyDraft.Checked += (_, _) => Release.IsChecked = false;
    }
    private void Confirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
