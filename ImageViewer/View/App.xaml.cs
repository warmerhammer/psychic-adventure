using System.Windows;
using ImageViewer.Data.Database;

namespace ImageViewer.View;

/// <summary>
///     Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        await DataAccess.InitializeAsync();

        var window = new MainWindow();
        window.Show();
    }
}