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
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.Services.Import;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.Interfaces.Library;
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

            // Scan the visual novel sync directory (creating Read Later if missing) and watch it for changes.
            _ = StartLibraryAsync(ServiceProvider.GetRequiredService<LibraryService>());
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync("App.xaml.cs > OnStartup() Exception :: " + ex.Message);
        }
    }

    private static async Task StartLibraryAsync(LibraryService library)
    {
        try
        {
            await library.StartAsync();

            // One AVN row per library entry (play time, saved scenes), kept up to date with the library.
            ServiceProvider!.GetRequiredService<LibraryAvnSync>().Start();

            // Steam: the visual novels installed through Steam (after the library, so linked apps are known), and the
            // ownership index every card's badge reads. A finished catalog sync can change which apps are visual novels.
            var services = ServiceProvider!;
            services.GetRequiredService<IVnOwnershipService>();
            var steam = services.GetRequiredService<SteamLibraryService>();
            services.GetRequiredService<IMessenger>()
                .Register<SteamLibraryService, DataModels.Browser.Catalog.CatalogUpdatedMessage>(steam, (s, message) =>
                {
                    if (message.Completed) _ = s.ReloadCatalogAsync();
                });
            await steam.StartAsync();

            // The Import Manager watches for downloads from startup, not only once its page is opened.
            var queue = ServiceProvider.GetRequiredService<ImportQueue>();
            ServiceProvider.GetRequiredService<IMessenger>()
                .Register<ImportQueue, QueueImportFile>(queue, (q, message) => _ = q.AddFileAsync(message.Path));
            await queue.StartAsync();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync("App.xaml.cs > StartLibraryAsync() Exception :: " + ex.Message);
        }
    }

    /// <summary>
    /// Opens another main window: its own sidebar, Library, browser (tabs, downloads) and Import Manager, over the
    /// same library and database. <paramref name="initial"/> is the page it starts on, if any.
    /// </summary>
    public static void OpenNewMainWindow(OpenRequest? initial = null)
    {
        if (ServiceProvider == null) return;

        var viewModel = ServiceProvider.GetRequiredService<MainWindowViewModel>();
        var window = new MainWindow { DataContext = viewModel };

        // Cascade from the window the request came from, so the new one doesn't sit exactly on top of it.
        var from = Current.Windows.OfType<MainWindow>().FirstOrDefault(w => w.IsActive) ?? Current.MainWindow;
        if (from is { WindowState: WindowState.Normal })
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = from.Left + 32;
            window.Top = from.Top + 32;
            window.Width = from.ActualWidth;
            window.Height = from.ActualHeight;
        }

        window.Show();
        if (initial != null) viewModel.Open(initial);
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
        services.AddSingleton<VnTableRepo>();
        services.AddSingleton<ImportRepo>();
        services.AddSingleton<GalleryRepo>();
        services.AddSingleton<RenpyService>();
        services.AddSingleton<ScrapingEngine>();
        services.AddSingleton<DownloadRepo>();
        services.AddSingleton<IMessenger>(WeakReferenceMessenger.Default);
        services.AddSingleton<ExtractZipService>();
        services.AddSingleton<VnProcessService>();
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

        // Visual novel library (docs/ARCHITECTURE.md)
        services.AddSingleton<ILibrarySettings, LibrarySettings>();
        services.AddSingleton<IUiDispatcher, WpfUiDispatcher>();
        services.AddSingleton<IRecycleBin, WindowsRecycleBin>();
        services.AddSingleton<LibraryService>();
        services.AddSingleton<IExecutablePicker, WpfExecutablePicker>();
        services.AddSingleton<LibraryAvnSync>();
        services.AddSingleton<IVnLauncher, VnLauncher>();
        services.AddSingleton<GalleryFactory>();

        // Steam library and ownership (docs/ARCHITECTURE.md, "Steam" and "Ownership")
        services.AddSingleton<ISteamSettings>(sp => (LibrarySettings)sp.GetRequiredService<ILibrarySettings>());
        services.AddSingleton<IWishlistPageSettings>(sp => (LibrarySettings)sp.GetRequiredService<ILibrarySettings>());
        services.AddSingleton<SqliteSteamLibraryStore>();
        services.AddSingleton<ISteamLibraryStore>(sp => sp.GetRequiredService<SqliteSteamLibraryStore>());
        services.AddSingleton<ISteamVnCatalog>(sp => sp.GetRequiredService<SqliteSteamLibraryStore>());
        services.AddSingleton(sp => new SteamLibraryService(
            sp.GetRequiredService<ISteamSettings>(),
            sp.GetRequiredService<ISteamLibraryStore>(),
            sp.GetRequiredService<ISteamVnCatalog>(),
            sp.GetRequiredService<LibraryService>(),
            sp.GetRequiredService<IUiDispatcher>(),
            SteamLibrary.FindSteamPath,
            sp.GetService<ILogger<SteamLibraryService>>()));
        services.AddSingleton<IVnOwnershipService, VnOwnershipService>();

        // Visual novel details page (docs/ARCHITECTURE.md, "Store cards and the details page")
        services.AddSingleton<IWishlistService, SqliteWishlistService>();
        services.AddSingleton<IReviewService, LocalReviewService>();
        services.AddSingleton<IRecommendationService>(_ => new CatalogRecommendationService(ConnectionStringFactory.Build()));
        services.AddSingleton(sp => new VnLinks(sp.GetRequiredService<StoreLinkResolver>().ResolveAsync));

        // Import Manager
        services.AddSingleton(new FileStability());
        services.AddSingleton<ImportWatcher>();
        services.AddSingleton<IImportStore, SqliteImportStore>();
        services.AddSingleton<IImportHistoryRepo>(sp => sp.GetRequiredService<IImportStore>());
        services.AddSingleton<ArchiveImporter>();
        // Suggests which visual novel a download is (wishlist first, then the catalog); applied only when confirmed.
        services.AddSingleton<ICatalogTitleSearch>(_ => new SqliteCatalogTitleSearch(ConnectionStringFactory.Build()));
        services.AddSingleton(sp => new DownloadMatcher(sp.GetRequiredService<IWishlistService>(),
            sp.GetRequiredService<ICatalogTitleSearch>()));
        services.AddSingleton<ImportQueue>();
        services.AddSingleton<IImportDialogs, WpfImportDialogs>();
        services.AddSingleton<ImageViewer_AVN.ViewModels.Workspaces.Browser.IVnTitlePicker, ImageViewer_AVN.View.Browser.WpfVnTitlePicker>();

        // Register ViewModels
        services.AddTransient<ImportPanelViewModel>();
        services.AddTransient<BrowserShellViewModel>();
        services.AddTransient<MainWindowViewModel>();
        services.AddTransient<SteamSettingsViewModel>();
        services.AddTransient<ImportManagerViewModel>();
        services.AddTransient<NavigationSidebarViewModel>();
        services.AddTransient<LibraryShellViewModel>();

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