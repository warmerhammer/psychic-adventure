using System.Windows;
using System.Windows.Controls;

namespace ImageViewer.View.Browser;

public partial class DownloadToastPanel : UserControl
{
    public DownloadToastPanel()
    {
        InitializeComponent();
    }

    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public static readonly DependencyProperty IsOpenProperty =
        DependencyProperty.Register(nameof(IsOpen), typeof(bool), typeof(DownloadToastPanel),
            new PropertyMetadata(false, OnIsOpenChanged));

    private static void OnIsOpenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // Optional: if you want to do code-behind logic
    }
}