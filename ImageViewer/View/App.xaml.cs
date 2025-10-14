using System.Windows;
using ImageViewer.Data;
using ImageViewer.ViewModels;

namespace ImageViewer;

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