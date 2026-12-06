using System.ComponentModel;
using System.Windows;
using NessBike.App.ViewModels;
namespace NessBike.App;
public partial class MainWindow : Window
{
    private bool closed;
    public MainWindow(DashboardViewModel viewModel)
    {
        InitializeComponent();
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(1020, workArea.Width - 48);
        Height = Math.Min(820, workArea.Height - 48);
        MinHeight = Math.Min(520, workArea.Height - 48);
        DataContext = viewModel;
        Closing += OnClosing;
    }
    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (closed) return;
        e.Cancel = true;
        IsEnabled = false;
        try { await ((DashboardViewModel)DataContext).CloseAsync(); }
        finally { closed = true; Close(); }
    }
}
