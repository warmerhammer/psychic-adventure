using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;

namespace ImageViewer_AVN.View.Browser;

/// <summary>A visual novel's details page; DataContext is a <see cref="VnDetailsViewModel"/>.</summary>
public partial class VnDetailsPage : UserControl
{
    private VnDetailsViewModel? _vm;

    public VnDetailsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Show(DataContext as VnDetailsViewModel);
        Unloaded += (_, _) => Show(null);
        // Going from one details page to another (a similar card) can reuse this view with a new DataContext.
        DataContextChanged += (_, _) =>
        {
            if (IsLoaded) Show(DataContext as VnDetailsViewModel);
        };
    }

    private async void Show(VnDetailsViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm)) return;
        var previous = _vm;
        _vm = vm;
        try
        {
            if (previous != null) await previous.DetachAsync();
            if (vm == null) return;
            // The shell's scroller is shared with the page this came from: start at the top.
            FindAncestor<ScrollViewer>(this)?.ScrollToTop();
            await vm.AttachAsync();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"VnDetailsPage.xaml.cs > Show() :: {ex.Message}");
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
