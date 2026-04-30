using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;

namespace ImageViewer_AVN.View.Browser.DownloadToastPanelControl;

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
        var isOpenValue = (bool)e.NewValue;
        var isOpen = (bool)d.GetValue(IsOpenProperty);
    }

    private void Close_ToastPanel(object sender, RoutedEventArgs e)
    {
        IsOpen = false;
    }
}