using System.Windows;
using ImageViewer.Data.Database;
using ImageViewer.Repos;
using ImageViewer.Repos.DataLayer;
using ImageViewer.Services.ScrapingEngine;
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
    private string? _connectionString;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 1. Init DB Schema
        _connectionString = ConnectionStringFactory.Build();
        await new SqliteConnectionFactory(_connectionString).CreateOpenConnectionAsync();

        // 2. DI Registration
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
        services.AddSingleton<ScrapingEngine>();
        services.AddSingleton<ComicsTableRepo>();
        services.AddSingleton<ImportRepo>();
        if (_connectionString is not null)
            services.AddSingleton<IDbConnectionFactory>(
                new SqliteConnectionFactory(_connectionString));

        // Register ViewModels
        services.AddTransient<ImportPanelViewModel>();
        services.AddTransient<BrowserShellViewModel>();
        services.AddTransient<MainWindowViewModel>();
        services.AddTransient<DownloadManagerViewModel>();
        services.AddTransient<NavigationSidebarViewModel>();

        // Register Views
        services.AddTransient<MainWindow>();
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