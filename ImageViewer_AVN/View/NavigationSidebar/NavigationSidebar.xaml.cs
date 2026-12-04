using System.Windows;
using System.Windows.Controls;
using ImageViewer_AVN.View.Library;
using ImageViewer_AVN.ViewModels.Workspaces;

namespace ImageViewer_AVN.View;

public partial class NavigationSidebar : UserControl
{
    public NavigationSidebar()
    {
        InitializeComponent();

        // A row of the Library's collections list (under the Library item) was clicked: show the Library page, which
        // shows that row, and close the menu unless it's pinned.
        AddHandler(LibraryNav.RowInvokedEvent, new RoutedEventHandler((_, e) =>
        {
            e.Handled = true;
            (DataContext as NavigationSidebarViewModel)?.ShowLibrary();
        }));
    }
}
