using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;

namespace ImageViewer_AVN.View.Browser;

/// <summary>The Wishlist page; DataContext is a <see cref="WishlistViewModel"/>.</summary>
public partial class WishlistPage : UserControl
{
    private WishlistViewModel? _vm;

    public WishlistPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Show(DataContext as WishlistViewModel);
        Unloaded += (_, _) => Show(null);
        DataContextChanged += (_, _) =>
        {
            if (IsLoaded) Show(DataContext as WishlistViewModel);
        };
    }

    // Follows the wishlist while on screen; each visit reloads it, so changes made on a details page show up.
    private async void Show(WishlistViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm)) return;
        _vm?.Detach();
        _vm = vm;
        if (vm == null) return;
        try
        {
            FindAncestor<ScrollViewer>(this)?.ScrollToTop();
            await vm.AttachAsync();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"WishlistPage.xaml.cs > Show() :: {ex.Message}");
        }
    }

    private static T? FindAncestor<T>(DependencyObject child) where T : DependencyObject
    {
        var parent = VisualTreeHelper.GetParent(child);
        while (parent != null && parent is not T)
            parent = VisualTreeHelper.GetParent(parent);
        return parent as T;
    }
}
