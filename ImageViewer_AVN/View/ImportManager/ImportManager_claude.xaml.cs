using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using ImageViewer_AVN.ViewModels.Workspaces.ImportManager;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.View.ImportManager;

public partial class ImportManager_claude : UserControl
{
    private readonly ILogger<ImportManager_claude> _logger;

    public ImportManager_claude()
    {
        InitializeComponent();
        _logger = App.ServiceProvider!.GetRequiredService<ILogger<ImportManager_claude>>();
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
            if (DataContext is ImportManagerViewModel vm)
                await vm.OnUnloadAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "ImportManager_claude.xaml.cs > OnWindowClosing() Exception :: {exceptionMessage}",
                ex.Message);
        }
    }
}