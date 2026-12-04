using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ImageViewer_AVN.ViewModels.Workspaces.Library;

namespace ImageViewer_AVN.View.Library;

/// <summary>
/// View-only behavior of the Library page: dragging entries between collections, arrow keys to expand and collapse,
/// and focusing the inline name boxes. Everything that changes data goes through <see cref="LibraryShellViewModel"/>.
/// </summary>
public partial class LibraryShell : UserControl
{
    private const string EntriesFormat = "ImageViewer_AVN.LibraryEntryIds";
    private const double AutoScrollMargin = 24;

    private Point _pressPoint;
    private EntryRowViewModel? _pressedEntry;
    private bool _deferredSelect;
    private CollectionRowViewModel? _dropTarget;

    public LibraryShell()
    {
        InitializeComponent();
    }

    private LibraryShellViewModel? Shell => DataContext as LibraryShellViewModel;

    private static T? RowAt<T>(DependencyObject? source) where T : class
    {
        for (var d = source; d != null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is ListBoxItem item) return item.DataContext as T;
            if (d is TextBox or System.Windows.Controls.Primitives.ButtonBase) return null; // clicks on the name box or chevron aren't drags
        }

        return null;
    }

    // ---------------------------------------------------------------- drag source

    private void OnNavPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _pressPoint = e.GetPosition(Nav);
        _pressedEntry = RowAt<EntryRowViewModel>(e.OriginalSource as DependencyObject);
        _deferredSelect = false;

        // Pressing on an entry that's part of a multi-selection would collapse the selection to that one row before
        // a drag could start. Keep the selection; if the mouse comes up without dragging, select just that row then.
        if (_pressedEntry is { IsSelected: true } && Keyboard.Modifiers == ModifierKeys.None &&
            Shell?.SelectedEntries.Count > 1)
        {
            _deferredSelect = true;
            e.Handled = true;
            (Nav.ItemContainerGenerator.ContainerFromItem(_pressedEntry) as ListBoxItem)?.Focus();
        }
    }

    private void OnNavPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_deferredSelect && _pressedEntry != null) Shell?.Select(_pressedEntry);
        _deferredSelect = false;
        _pressedEntry = null;
    }

    private void OnNavPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _pressedEntry == null || Shell is not { } shell) return;

        var delta = e.GetPosition(Nav) - _pressPoint;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var ids = (_pressedEntry.IsSelected ? shell.SelectedEntries : [_pressedEntry]).Select(r => r.Id).ToArray();
        _deferredSelect = false;
        _pressedEntry = null;
        if (ids.Length == 0) return;

        try
        {
            DragDrop.DoDragDrop(Nav, new DataObject(EntriesFormat, ids), DragDropEffects.Move); // Esc cancels
        }
        finally
        {
            SetDropTarget(null);
        }
    }

    // ---------------------------------------------------------------- drop target

    private CollectionRowViewModel? TargetAt(DragEventArgs e)
    {
        var row = RowAt<LibraryNavRow>(e.OriginalSource as DependencyObject);
        return row switch
        {
            CollectionRowViewModel c => c,
            EntryRowViewModel en => en.CollectionRow,
            _ => null
        };
    }

    private void OnNavDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        AutoScroll(e);

        var ids = e.Data.GetData(EntriesFormat) as Guid[];
        var target = TargetAt(e);
        if (ids == null || target == null || Shell?.CanDropOn(target, ids) != true)
        {
            e.Effects = DragDropEffects.None;
            SetDropTarget(null);
            return;
        }

        e.Effects = DragDropEffects.Move;
        SetDropTarget(target);
    }

    private void OnNavDragLeave(object sender, DragEventArgs e)
    {
        // DragLeave also fires moving between rows; only clear when the pointer actually left the list.
        var position = e.GetPosition(Nav);
        if (position.X < 0 || position.Y < 0 || position.X > Nav.ActualWidth || position.Y > Nav.ActualHeight)
            SetDropTarget(null);
    }

    private async void OnNavDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var ids = e.Data.GetData(EntriesFormat) as Guid[];
        var target = TargetAt(e);
        SetDropTarget(null);
        if (ids == null || target == null || Shell is not { } shell) return;
        await shell.MoveEntriesAsync(ids, target);
    }

    private void SetDropTarget(CollectionRowViewModel? target)
    {
        if (_dropTarget == target) return;
        if (_dropTarget != null) _dropTarget.IsDropTarget = false;
        _dropTarget = target;
        if (target != null) target.IsDropTarget = true;
    }

    private void AutoScroll(DragEventArgs e)
    {
        if (FindScrollViewer(Nav) is not { } viewer) return;
        var y = e.GetPosition(Nav).Y;
        if (y < AutoScrollMargin) viewer.LineUp();
        else if (y > Nav.ActualHeight - AutoScrollMargin) viewer.LineDown();
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer viewer) return viewer;
            if (FindScrollViewer(child) is { } found) return found;
        }

        return null;
    }

    // ---------------------------------------------------------------- keyboard

    private void OnNavPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return; // typing a name
        var row = (e.OriginalSource as ListBoxItem)?.DataContext as LibraryNavRow;

        switch (e.Key)
        {
            case Key.Right when row is CollectionRowViewModel { IsExpanded: false } collection:
                collection.IsExpanded = true;
                e.Handled = true;
                break;
            case Key.Left when row is CollectionRowViewModel { IsExpanded: true } collection:
                collection.IsExpanded = false;
                e.Handled = true;
                break;
            case Key.Left when row is EntryRowViewModel { CollectionRow: { } parent }:
                Shell?.Select(parent);
                FocusRow(parent);
                e.Handled = true;
                break;
        }
    }

    private void FocusRow(LibraryNavRow row) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            (Nav.ItemContainerGenerator.ContainerFromItem(row) as ListBoxItem)?.Focus());

    // ---------------------------------------------------------------- inline name boxes

    private void OnEditBoxVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not TextBox box || e.NewValue is not true) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            box.Focus();
            box.SelectAll();
        });
    }

    private async void OnRenameBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CollectionRowViewModel row })
            await row.CommitOrCancelAsync();
    }

    private async void OnNewCollectionBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (Shell is not { IsCreatingCollection: true } shell) return;
        if (string.IsNullOrWhiteSpace(shell.NewCollectionName) || shell.NewCollectionError != null)
            shell.CancelNewCollectionCommand.Execute(null);
        else
            await shell.CommitNewCollectionCommand.ExecuteAsync(null);
    }
}

/// <summary>Gives collection rows and entry rows their own container style, so each gets its own context menu.</summary>
public sealed class LibraryNavItemStyleSelector : StyleSelector
{
    public Style? CollectionStyle { get; set; }
    public Style? EntryStyle { get; set; }

    public override Style? SelectStyle(object item, DependencyObject container) =>
        item switch
        {
            CollectionRowViewModel => CollectionStyle,
            EntryRowViewModel => EntryStyle,
            _ => base.SelectStyle(item, container)
        };
}
