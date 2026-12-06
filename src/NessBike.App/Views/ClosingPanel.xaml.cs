using System.Windows;
using System.Windows.Controls;

namespace NessBike.App.Views;

/// <summary>Shows progress and a recoverable storage error while the native window remains responsive.</summary>
public partial class ClosingPanel : UserControl
{
    public ClosingPanel() => InitializeComponent();
    private void FocusWhenVisible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible) Focus();
    }
    private void RetryClosing(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
