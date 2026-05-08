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