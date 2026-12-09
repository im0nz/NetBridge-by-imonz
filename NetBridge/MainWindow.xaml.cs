using System.ComponentModel;
using System.Windows;
using NetBridge.ViewModels;
using Wpf.Ui.Controls;

namespace NetBridge;

public partial class MainWindow : FluentWindow
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        if (Application.Current is App app)
        {
            app.HideToTray();
        }
        base.OnClosing(e);
    }
}
