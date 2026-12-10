using System.Windows;

namespace TFM_ACCOUNTING.Desktop.Views;

public partial class ReverseWindow : Window
{
    public ReverseWindow() => InitializeComponent();
    private void Confirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
