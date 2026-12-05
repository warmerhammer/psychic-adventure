using System.Windows;
using System.Windows.Controls;
using ImageViewer_AVN.ViewModels.Workspaces.Library;

namespace ImageViewer_AVN.View.Library;

/// <summary>
/// The Library page: whatever row is selected in the collections list (<see cref="LibraryNav"/>, in the navigation
/// sidebar). Everything that changes data goes through <see cref="LibraryShellViewModel"/>.
/// </summary>
public partial class LibraryShell : UserControl
{
    public LibraryShell()
    {
        InitializeComponent();
    }

    /// <summary>Opens a button's own context menu under it ("Add to collection" on a Steam app's page).</summary>
    private void OnOpenButtonMenu(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button) return;
        menu.DataContext = button.DataContext;
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
