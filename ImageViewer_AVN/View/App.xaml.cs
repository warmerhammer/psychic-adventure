using System.Windows;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.Repos;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.ScrapingEngine;
using ImageViewer_AVN.ViewModels.Workspaces;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;
using ImageViewer_AVN.ViewModels.Workspaces.Library;
using ImageViewer_AVN.Services;
using ImageViewer_AVN.Services.GameProcess;
using ImageViewer_AVN.Services.Steam;
using ImageViewer_AVN.Services.Vndb;
using ImageViewer_AVN.Services.Catalog;
using ImageViewer_AVN.Services.VNEngineServices;
using ImageViewer_AVN.ViewModels.Workspaces.AiEnhanceViewModel;
using ImageViewer_AVN.ViewModels.Workspaces.ImportManager;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RenpyService = ImageViewer_AVN.Services.VNEngineServices.RenpyService;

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
        try
        {
            base.OnStartup(e);

            // 1. Build connection string
            _connectionString = ConnectionStringFactory.Build();

            // 2. Create the factory once
            var connectionFactory = new SqliteConnectionFactory(_connectionString);

            // 3. Init DB schema using that factory
            await connectionFactory.CreateOpenConnectionAsync();

            // 4. DI Registration
            var serviceCollection = new ServiceCollection();
            ConfigureServices(serviceCollection, connectionFactory);

            ServiceProvider = serviceCollection.BuildServiceProvider();

            var mainWindow = new MainWindow
            {
                DataContext = ServiceProvider.GetRequiredService<MainWindowViewModel>()
            };
            mainWindow.Show();

            // Keep the local VNDB, F95zone and Steam catalog mirrors (the home page) up to date in the background.
            ServiceProvider.GetRequiredService<VndbSyncService>().Start();
            ServiceProvider.GetRequiredService<F95SyncService>().Start();
            ServiceProvider.GetRequiredService<SteamSyncService>().Start();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync("App.xaml.cs > OnStartup() Exception :: " + ex.Message);
        }
    }

    private void ConfigureServices(IServiceCollection services, SqliteConnectionFactory connectionFactory)
    {
        // logging
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Debug);
            builder.AddDebug();
        });

        // Register Services / repos
        // Register the same instance
        services.AddSingleton<IDbConnectionFactory>(connectionFactory);
        services.AddSingleton<GlobalContext>();
        services.AddSingleton<UserSettingsRepo>();
        services.AddSingleton<UserTableRepo>();
        services.AddSingleton<AvnTableRepo>();
        services.AddSingleton<ImportRepo>();
        services.AddSingleton<GalleryRepo>();
        services.AddSingleton<RenpyService>();
        services.AddSingleton<ScrapingEngine>();
        services.AddSingleton<DownloadRepo>();
        services.AddSingleton<IMessenger>(WeakReferenceMessenger.Default);
        services.AddSingleton<ExtractZipService>();
        services.AddSingleton<GameProcessService>();
        services.AddSingleton<TyranoService>();
        services.AddSingleton<EngineDetectorService>();
        services.AddSingleton<SteamInstallWatcher>();
        services.AddSingleton<IUserPromptService, WpfUserPromptService>();
        services.AddSingleton<ISavedSceneRepo, SavedSceneRepo>();
        services.AddSingleton<VndbApiClient>();
        services.AddSingleton<VndbRepo>();
        services.AddSingleton<VndbSyncService>();
        services.AddSingleton<F95ZoneRepo>();
        services.AddSingleton<F95CatalogRepo>();
        services.AddSingleton<CatalogRepo>();
        services.AddSingleton<F95SyncService>();
        services.AddSingleton<SteamStoreRepo>();
        services.AddSingleton<SteamCatalogRepo>();
        services.AddSingleton<SteamSyncService>();
        services.AddSingleton<StoreLinkResolver>();
        services.AddSingleton<SavedSearchRepo>();
        services.AddSingleton<ISearchSharingService, LocalSearchSharingService>();

        // Register ViewModels
        services.AddTransient<ImportPanelViewModel>();
        services.AddTransient<BrowserShellViewModel>();
        services.AddTransient<MainWindowViewModel>();
        services.AddTransient<ImportManagerViewModel>();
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