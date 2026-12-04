using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ImageViewer_AVN.ViewModels.Workspaces.Library;

namespace ImageViewer_AVN.View.Library;

/// <summary>
/// View-only behavior of the Library's collections list (in the navigation sidebar): dragging entries between
/// collections and Steam apps into collections, arrow keys to expand and collapse, and focusing the inline name boxes.
/// Everything that changes data goes through <see cref="LibraryShellViewModel"/>.
/// </summary>
public partial class LibraryNav : UserControl
{
    /// <summary>
    /// A row was clicked (no Ctrl or Shift, no drag) or Enter was pressed on it: the navigation sidebar shows the
    /// Library page and closes if it isn't pinned.
    /// </summary>
    public static readonly RoutedEvent RowInvokedEvent = EventManager.RegisterRoutedEvent(
        nameof(RowInvoked), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(LibraryNav));

    public event RoutedEventHandler RowInvoked
    {
        add => AddHandler(RowInvokedEvent, value);
        remove => RemoveHandler(RowInvokedEvent, value);
    }

    private const string EntriesFormat = "ImageViewer_AVN.LibraryEntryIds";
    private const string SteamAppsFormat = "ImageViewer_AVN.SteamAppIds";
    private const double AutoScrollMargin = 24;

    private Point _pressPoint;
    private LibraryNavRow? _pressedRow; // an entry or a Steam app: the rows that can be dragged
    private bool _deferredSelect;
    private LibraryNavRow? _clickedRow; // the row under a plain left press, invoked if the mouse comes up on it
    private DispatcherTimer? _pendingInvoke; // a click on a collection, waiting to see if it's a double-click (rename)
    private CollectionRowViewModel? _dropTarget;

    public LibraryNav()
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
        _pendingInvoke?.Stop(); // a second click: a double-click renames the collection instead
        _pressPoint = e.GetPosition(Nav);
        _pressedRow = RowAt<LibraryNavRow>(e.OriginalSource as DependencyObject);
        _clickedRow = Keyboard.Modifiers == ModifierKeys.None ? _pressedRow : null;
        if (_pressedRow is not (EntryRowViewModel or SteamAppRowViewModel)) _pressedRow = null;
        _deferredSelect = false;

        // Pressing on a row that's part of a multi-selection would collapse the selection to that one row before
        // a drag could start. Keep the selection; if the mouse comes up without dragging, select just that row then.
        var selectedOfKind = _pressedRow switch
        {
            EntryRowViewModel => Shell?.SelectedEntries.Count ?? 0,
            SteamAppRowViewModel => Shell?.SelectedSteamApps.Count ?? 0,
            _ => 0
        };
        if (_pressedRow is { IsSelected: true } && Keyboard.Modifiers == ModifierKeys.None && selectedOfKind > 1)
        {
            _deferredSelect = true;
            e.Handled = true;
            (Nav.ItemContainerGenerator.ContainerFromItem(_pressedRow) as ListBoxItem)?.Focus();
        }
    }

    private void OnNavPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_deferredSelect && _pressedRow != null) Shell?.Select(_pressedRow);
        _deferredSelect = false;
        _pressedRow = null;

        var clicked = _clickedRow;
        _clickedRow = null;
        if (clicked == null || RowAt<LibraryNavRow>(e.OriginalSource as DependencyObject) != clicked) return;

        if (clicked is CollectionRowViewModel)
        {
            // Double-clicking a collection's name renames it: wait until it can't be one before leaving the menu.
            _pendingInvoke ??= new DispatcherTimer(DispatcherPriority.Input, Dispatcher);
            _pendingInvoke.Interval = TimeSpan.FromMilliseconds(GetDoubleClickTime());
            _pendingInvoke.Tick -= OnPendingInvoke;
            _pendingInvoke.Tick += OnPendingInvoke;
            _pendingInvoke.Start();
        }
        else
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => RaiseEvent(new RoutedEventArgs(RowInvokedEvent, this)));
        }
    }

    private void OnPendingInvoke(object? sender, EventArgs e)
    {
        _pendingInvoke?.Stop();
        if (Shell?.Current is CollectionRowViewModel { IsEditing: true }) return;
        RaiseEvent(new RoutedEventArgs(RowInvokedEvent, this));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    private void OnNavPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _pressedRow == null || Shell is not { } shell) return;

        var delta = e.GetPosition(Nav) - _pressPoint;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        // Entries move between collections; Steam apps are linked into one (a copy of nothing: Steam's folders stay).
        DataObject? data = _pressedRow switch
        {
            EntryRowViewModel entry => new DataObject(EntriesFormat,
                (entry.IsSelected ? shell.SelectedEntries : [entry]).Select(r => r.Id).ToArray()),
            SteamAppRowViewModel app => new DataObject(SteamAppsFormat,
                (app.IsSelected ? shell.SelectedSteamApps : [app]).Select(r => r.AppId).ToArray()),
            _ => null
        };
        var effect = _pressedRow is SteamAppRowViewModel ? DragDropEffects.Link : DragDropEffects.Move;
        _deferredSelect = false;
        _pressedRow = null;
        _clickedRow = null; // a drag, not a click
        if (data == null) return;

        try
        {
            DragDrop.DoDragDrop(Nav, data, effect); // Esc cancels
        }
        finally
        {
            SetDropTarget(null);
        }
    }

    // ---------------------------------------------------------------- drop target

    private CollectionRowViewModel? TargetAt(DragEventArgs e)
    {
        // Only collections (or an entry inside one) take drops: the Steam section is read-only.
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

        var target = TargetAt(e);
        var effect = DragDropEffects.None;
        if (target != null && Shell is { } shell)
        {
            if (e.Data.GetData(EntriesFormat) is Guid[] ids && shell.CanDropOn(target, ids)) effect = DragDropEffects.Move;
            else if (e.Data.GetData(SteamAppsFormat) is long[] appIds && shell.CanDropSteamOn(target, appIds))
                effect = DragDropEffects.Link;
        }

        e.Effects = effect;
        SetDropTarget(effect == DragDropEffects.None ? null : target);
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
        var target = TargetAt(e);
        SetDropTarget(null);
        if (target == null || Shell is not { } shell) return;
        if (e.Data.GetData(EntriesFormat) is Guid[] ids) await shell.MoveEntriesAsync(ids, target);
        else if (e.Data.GetData(SteamAppsFormat) is long[] appIds) await shell.AddSteamAppsAsync(appIds, target);
    }

    private void SetDropTarget(CollectionRowViewModel? target)
    {
        if (_dropTarget == target) return;
        if (_dropTarget != null) _dropTarget.IsDropTarget = false;
        _dropTarget = target;
        if (target != null) target.IsDropTarget = true;
    }

    /// <summary>Scrolls the sidebar while dragging near its top or bottom edge.</summary>
    private void AutoScroll(DragEventArgs e)
    {
        if (FindAncestor<ScrollViewer>(this) is not { } viewer) return;
        var y = e.GetPosition(viewer).Y;
        if (y < AutoScrollMargin) viewer.LineUp();
        else if (y > viewer.ActualHeight - AutoScrollMargin) viewer.LineDown();
    }

    private static T? FindAncestor<T>(DependencyObject start) where T : DependencyObject
    {
        for (var d = VisualTreeHelper.GetParent(start); d != null; d = VisualTreeHelper.GetParent(d))
            if (d is T found) return found;
        return null;
    }

    // ---------------------------------------------------------------- keyboard

    private void OnNavPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return; // typing a name
        var row = (e.OriginalSource as ListBoxItem)?.DataContext as LibraryNavRow;

        switch (e.Key)
        {
            case Key.Enter when row != null && Keyboard.Modifiers == ModifierKeys.None:
                RaiseEvent(new RoutedEventArgs(RowInvokedEvent, this));
                e.Handled = true;
                break;
            case Key.Right when row is IExpandableRow { IsExpanded: false } expandable:
                expandable.IsExpanded = true;
                e.Handled = true;
                break;
            case Key.Left when row is IExpandableRow { IsExpanded: true } expandable:
                expandable.IsExpanded = false;
                e.Handled = true;
                break;
            case Key.Left when ParentOf(row) is { } parent:
                Shell?.Select(parent);
                FocusRow(parent);
                e.Handled = true;
                break;
        }
    }

    /// <summary>The row Left moves to: an entry's collection, a Steam app's section, Other Steam games' Steam header.</summary>
    private LibraryNavRow? ParentOf(LibraryNavRow? row) => row switch
    {
        EntryRowViewModel { CollectionRow: { } collection } => collection,
        SteamAppRowViewModel app when Shell is { } shell => app.App.IsVn ? shell.SteamSection : shell.OtherSteam,
        OtherSteamRowViewModel when Shell is { } shell => shell.SteamSection,
        _ => null
    };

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

/// <summary>Gives each kind of nav row its own container style, so each gets its own context menu.</summary>
public sealed class LibraryNavItemStyleSelector : StyleSelector
{
    public Style? CollectionStyle { get; set; }
    public Style? EntryStyle { get; set; }
    public Style? SteamSectionStyle { get; set; }
    public Style? SteamAppStyle { get; set; }

    public override Style? SelectStyle(object item, DependencyObject container) =>
        item switch
        {
            CollectionRowViewModel => CollectionStyle,
            EntryRowViewModel => EntryStyle,
            SteamSectionRowViewModel or OtherSteamRowViewModel => SteamSectionStyle,
            SteamAppRowViewModel => SteamAppStyle,
            _ => base.SelectStyle(item, container)
        };
}
