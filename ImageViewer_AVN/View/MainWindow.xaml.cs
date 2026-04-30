using ImageViewer_AVN.ViewModels;
using System.Windows;
using System.Windows.Input;
using ImageViewer_AVN.ViewModels.Workspaces;

namespace ImageViewer_AVN;

/// <summary>
///     Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    private bool _isMaximized = false;

    public MainWindow()
    {
        InitializeComponent();
    }


    private void SysCmd_CanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = true;
        e.Handled = true;
    }

    private void Close_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        SystemCommands.CloseWindow((Window)e.Parameter);
    }

    private void Minimize_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        SystemCommands.MinimizeWindow((Window)e.Parameter);
    }

    private void Maximize_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (!_isMaximized)
        {
            SystemCommands.MaximizeWindow((Window)e.Parameter);
        }

        else
        {
            SystemCommands.RestoreWindow((Window)e.Parameter);
        }


        _isMaximized = !_isMaximized;
    }

    private void Toolbar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            SystemCommands.MaximizeWindow(this);
        else
            this.DragMove();
    }
}