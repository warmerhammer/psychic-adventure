using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace ImageViewer_AVN.View.Components.SearchBoxWithPlaceHolderControl;

public partial class SearchBoxWithPlaceHolder : UserControl
{
    public SearchBoxWithPlaceHolder()
    {
        InitializeComponent();

        PartTextBox.GotFocus += (_, __) => IsTextBoxFocused = true;
        PartTextBox.LostFocus += (_, __) => IsTextBoxFocused = false;
    }

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(SearchBoxWithPlaceHolder),
            new FrameworkPropertyMetadata(
                string.Empty,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public static readonly DependencyProperty PlaceholderTextProperty =
        DependencyProperty.Register(nameof(PlaceholderText), typeof(string), typeof(SearchBoxWithPlaceHolder),
            new PropertyMetadata("Search..."));

    public string PlaceholderText
    {
        get => (string)GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    public new static readonly DependencyProperty ForegroundProperty =
        DependencyProperty.Register(nameof(Foreground), typeof(Brush), typeof(SearchBoxWithPlaceHolder),
            new PropertyMetadata(Brushes.DimGray));

    public new Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public static readonly DependencyProperty TextForegroundProperty =
        DependencyProperty.Register(nameof(TextForeground), typeof(Brush), typeof(SearchBoxWithPlaceHolder),
            new PropertyMetadata(null, OnTextForegroundChanged));

    /// <summary>Color of the typed text and caret. Null keeps the TextBox default (dark text).
    /// <see cref="Foreground"/> stays the placeholder color.</summary>
    public Brush? TextForeground
    {
        get => (Brush?)GetValue(TextForegroundProperty);
        set => SetValue(TextForegroundProperty, value);
    }

    private static void OnTextForegroundChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var box = ((SearchBoxWithPlaceHolder)d).PartTextBox;
        if (e.NewValue is Brush brush)
        {
            box.Foreground = brush;
            box.CaretBrush = brush;
        }
        else
        {
            box.ClearValue(Control.ForegroundProperty);
            box.ClearValue(TextBoxBase.CaretBrushProperty);
        }
    }

    public static readonly DependencyProperty IsTextBoxFocusedProperty =
        DependencyProperty.Register(nameof(IsTextBoxFocused), typeof(bool), typeof(SearchBoxWithPlaceHolder));

    public bool IsTextBoxFocused
    {
        get => (bool)GetValue(IsTextBoxFocusedProperty);
        set => SetValue(IsTextBoxFocusedProperty, value);
    }

    public static readonly DependencyProperty IsReadOnlyProperty =
        DependencyProperty.Register(nameof(IsReadOnly), typeof(bool), typeof(SearchBoxWithPlaceHolder),
            new PropertyMetadata(false));

    /// <summary>When true the text can't be edited and Enter doesn't fire <see cref="EnterCommand"/>.</summary>
    public bool IsReadOnly
    {
        get => (bool)GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public static readonly DependencyProperty EnterCommandProperty =
        DependencyProperty.Register(
            nameof(EnterCommand),
            typeof(ICommand),
            typeof(SearchBoxWithPlaceHolder),
            new PropertyMetadata(null));

    public ICommand EnterCommand
    {
        get => (ICommand)GetValue(EnterCommandProperty);
        set => SetValue(EnterCommandProperty, value);
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !IsReadOnly)
        {
            if (EnterCommand?.CanExecute(Text) == true)
                EnterCommand.Execute(Text);
        }
    }
}