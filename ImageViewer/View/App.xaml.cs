using System.Windows;
using ImageViewer.Data.Database;
using ImageViewer.Repos;
using ImageViewer.ViewModels.Workspaces;
using ImageViewer.ViewModels.Workspaces.Browser;
using ImageViewer.ViewModels.Workspaces.DownloadManager;
using Microsoft.Extensions.DependencyInjection;

namespace ImageViewer.View;

/// <summary>
///     Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private IServiceProvider? _serviceProvider;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        await DataAccess.InitializeAsync();
        var serviceCollection = new ServiceCollection();
        ConfigureServices(serviceCollection);

        _serviceProvider = serviceCollection.BuildServiceProvider();

        var mainWindow = new MainWindow
        {
            DataContext = _serviceProvider.GetRequiredService<MainWindowViewModel>()
        };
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
        services.AddSingleton<DownloadManagerViewModel>();
        services.AddSingleton<NavigationSidebarViewModel>();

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