using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using ImageViewer_AVN.ViewModels.Workspaces.DownloadManager;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.View.DownloadManager;

public partial class DownloadManager_claude : UserControl
{
    private readonly ILogger<DownloadManager_claude> _logger;

    public DownloadManager_claude()
    {
        InitializeComponent();
        _logger = App.ServiceProvider!.GetRequiredService<ILogger<DownloadManager_claude>>();
        Loaded += (s, e) =>
        {
            var window = Window.GetWindow(this);
            if (window != null)
                window.Closing += OnWindowClosing;
        };
    }

    private async void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        try
        {
            if (DataContext is DownloadManagerViewModel vm)
                await vm.OnUnloadAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "DownloadManager_claude.xaml.cs > OnWindowClosing() Exception :: {exceptionMessage}",
                ex.Message);
        }
    }
}