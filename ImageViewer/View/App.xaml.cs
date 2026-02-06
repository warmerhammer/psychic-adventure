using System.Windows;
using ImageViewer.Data.Database;
using ImageViewer.Interfaces;
using ImageViewer.Repos;
using ImageViewer.ViewModels;
using ImageViewer.ViewModels.Workspaces;
using ImageViewer.ViewModels.Workspaces.Browser;
using Microsoft.Extensions.DependencyInjection;

namespace ImageViewer.View;

/// <summary>
///     Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private IServiceProvider _serviceProvider;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        await DataAccess.InitializeAsync();
        var serviceCollection = new ServiceCollection();
        ConfigureServices(serviceCollection);

        _serviceProvider = serviceCollection.BuildServiceProvider();

        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    private void ConfigureServices(IServiceCollection services)
    {
        // Register Services / repos
        services.AddSingleton<ImportRepo>();

        // Register ViewModels
        services.AddSingleton<ImportPanelViewModel>();
        services.AddSingleton<BrowserShellViewModel>();
        services.AddSingleton<MainWindowViewModel>();

        // Register Views
        services.AddSingleton<MainWindow>();
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        // Dispose of services if needed
        if (_serviceProvider is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}