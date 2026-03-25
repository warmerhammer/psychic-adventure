using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ImageViewer.ViewModels.Workspaces.Library;

namespace ImageViewer.View.LocalLibrary;

public partial class PageView : UserControl
{
    public PageView()
    {
        InitializeComponent();
        SizeChanged += OnViewSizeChanged;
    }

    private void OnViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (DataContext is PageViewViewModel vm)
        {
            vm.FitHeight = e.NewSize.Height - TopBar.Height - 4 - BottomBar.Height - 4;
        }
    }
}