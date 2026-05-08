using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ImageViewer_AVN.ViewModels.Workspaces.AiEnhanceViewModel;
using ImageViewer_AVN.Commands;

namespace ImageViewer_AVN.View.AiEnhanceWindow;

public partial class AiEnhanceWindow : Window
{
    public AiEnhanceWindow(string comicTitle, int pageNumber)
    {
        InitializeComponent();

        if (DataContext is AiEnhanceViewModel vm)
        {
            vm.PageSubtitle = $"{comicTitle} · Page {pageNumber}";

            // Wire close via event rather than holding a Window reference in the VM
            vm.RequestClose += Close;
        }
    }

    // ── Draggable frameless window ───────────────────────────

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    // ── Option card selection ────────────────────────────────

    private void OptionCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement clickedCard) return;

        // Walk up to find the UniformGrid that contains the sibling cards
        var grid = FindParentUniformGrid(clickedCard);
        if (grid == null) return;

        // Deselect all siblings, select the clicked one
        foreach (var child in grid.Children.OfType<Border>())
            SetCardSelected(child, selected: false);

        SetCardSelected(clickedCard as Border ?? FindAncestorBorder(clickedCard), selected: true);

        // Push the selected mode into the VM
        if (DataContext is not AiEnhanceViewModel vm) return;

        var tag = clickedCard.Tag as string
                  ?? (clickedCard.TemplatedParent as FrameworkElement)?.Tag as string
                  ?? string.Empty;

        ApplyModeToViewModel(vm, tag);

        e.Handled = true;
    }

    /// <summary>
    /// Updates whichever mode property is relevant to the currently active tab.
    /// </summary>
    private static void ApplyModeToViewModel(AiEnhanceViewModel vm, string tag)
    {
        switch (vm.SelectedTabIndex)
        {
            case 0: vm.EnhancementMode = tag; break;
            case 1: vm.ColorMode = tag; break;
            case 2: /* style handled by ListBox binding */ break;
            case 3: vm.UpscaleFactor = tag; break;
            case 4: vm.RestorationType = tag; break;
        }
    }

    // ── Visual helpers ───────────────────────────────────────

    private static void SetCardSelected(Border? card, bool selected)
    {
        if (card == null) return;

        if (selected)
        {
            card.Background = GetBrush("Red50ColorBrush");
            card.BorderBrush = GetBrush("Red500ColorBrush");
        }
        else
        {
            card.Background = GetBrush("Gray50ColorBrush");
            card.BorderBrush = GetBrush("Gray200ColorBrush");
        }
    }

    private static Brush GetBrush(string key) =>
        (Brush)Application.Current.Resources[key];

    // ── Tree walking ─────────────────────────────────────────

    private static UniformGrid? FindParentUniformGrid(DependencyObject child)
    {
        var current = VisualTreeHelper.GetParent(child);
        while (current != null)
        {
            if (current is UniformGrid grid) return grid;
            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    /// <summary>
    /// When the click lands on an inner element (StackPanel, TextBlock, icon),
    /// walk up until we reach the Border that represents the card.
    /// </summary>
    private static Border? FindAncestorBorder(DependencyObject child)
    {
        var current = VisualTreeHelper.GetParent(child);
        while (current != null)
        {
            if (current is Border border) return border;
            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }
}