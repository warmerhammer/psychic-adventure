using System.Windows;
using ImageViewer.ViewModels;

namespace ImageViewer;

/// <summary>
///     Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var window = new MainWindow();
        // Create the ViewModel to which 
        // the main window binds. 
        // var path = "Data/images.xml";
        // var viewModel = new MainWindowViewModel();
        // When the ViewModel asks to be closed, 
        // close the window. 
        // viewModel.RequestClose += delegate { window.Close(); };
        // Allow all controls in the window to 
        // bind to the ViewModel by setting the 
        // DataContext, which propagates down 
        // the element tree. 
        // window.DataContext = viewModel;
        window.Show();
    }
}