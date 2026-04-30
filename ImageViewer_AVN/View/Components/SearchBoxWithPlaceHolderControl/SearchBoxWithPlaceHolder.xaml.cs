using System.Windows;
using System.Windows.Controls;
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

    public static readonly DependencyProperty IsTextBoxFocusedProperty =
        DependencyProperty.Register(nameof(IsTextBoxFocused), typeof(bool), typeof(SearchBoxWithPlaceHolder));

    public bool IsTextBoxFocused
    {
        get => (bool)GetValue(IsTextBoxFocusedProperty);
        set => SetValue(IsTextBoxFocusedProperty, value);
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
        if (e.Key == Key.Enter)
        {
            if (EnterCommand?.CanExecute(Text) == true)
                EnterCommand.Execute(Text);
        }
    }
}