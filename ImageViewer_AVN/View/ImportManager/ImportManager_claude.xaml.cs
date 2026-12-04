using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ImageViewer_AVN.View.ImportManager;

/// <summary>The Import Manager page. Everything it does goes through <c>ImportManagerViewModel</c>.</summary>
public partial class ImportManager_claude : UserControl
{
    public ImportManager_claude()
    {
        InitializeComponent();
    }

    private void OnNewCollectionBoxVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not TextBox box || e.NewValue is not true) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            box.Focus();
            box.SelectAll();
        });
    }
}
