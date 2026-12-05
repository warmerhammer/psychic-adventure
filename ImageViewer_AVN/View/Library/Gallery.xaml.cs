using System.Windows.Controls;
using System.Windows.Input;
using ImageViewer_AVN.ViewModels.Workspaces.Library;

namespace ImageViewer_AVN.View.Library;

/// <summary>The gallery page of one visual novel. See <see cref="GalleryViewModel"/>.</summary>
public partial class Gallery : UserControl
{
    public Gallery()
    {
        InitializeComponent();
    }

    // Esc closes the full-size screenshot preview.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DataContext is GalleryViewModel { IsPreviewOpen: true } vm)
        {
            vm.ClosePreviewCommand.Execute(null);
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }
}
