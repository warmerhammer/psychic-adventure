using System.Windows;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.Repos;
using ImageViewer_AVN.Repos.DataLayer;
using ImageViewer_AVN.Services.ScrapingEngine;
using ImageViewer_AVN.ViewModels.Workspaces;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;
using ImageViewer_AVN.ViewModels.Workspaces.DownloadManager;
using ImageViewer_AVN.ViewModels.Workspaces.Library;
using ImageViewer_AVN.Services;
using ImageViewer_AVN.ViewModels.Workspaces.AiEnhanceViewModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.View;

/// <summary>
///     Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    public static IServiceProvider? ServiceProvider { get; private set; }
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

        ServiceProvider = serviceCollection.BuildServiceProvider();

        var mainWindow = new MainWindow
        {
            DataContext = ServiceProvider.GetRequiredService<MainWindowViewModel>()
        };
        mainWindow.Show();
    }

    private void ConfigureServices(IServiceCollection services)
    {
        // logging
        services.AddLogging(builder => { builder.AddDebug(); });

        // Register Services / repos
        if (_connectionString is not null)
            services.AddSingleton<IDbConnectionFactory>(
                new SqliteConnectionFactory(_connectionString));
        services.AddSingleton<GlobalContext>();
        services.AddSingleton<UserSettingsRepo>();
        services.AddSingleton<UserTableRepo>();
        services.AddSingleton<ComicsTableRepo>();
        services.AddSingleton<ImportRepo>();
        services.AddSingleton<GalleryRepo>();
        services.AddSingleton<ScrapingEngine>();
        services.AddSingleton<IMessenger>(WeakReferenceMessenger.Default);

        // Register ViewModels
        services.AddTransient<ImportPanelViewModel>();
        services.AddTransient<BrowserShellViewModel>();
        services.AddTransient<MainWindowViewModel>();
        services.AddTransient<DownloadManagerViewModel>();
        services.AddTransient<NavigationSidebarViewModel>();
        services.AddTransient<BoltImageGalleryViewModel>();
        services.AddTransient<GalleryViewModel>();
        services.AddTransient<PageViewViewModel>();

        // Register Views
        services.AddSingleton<MainWindow>();
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        // Dispose of services if needed
        if (ServiceProvider is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}