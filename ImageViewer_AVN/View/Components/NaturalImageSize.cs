using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ImageViewer_AVN.View.Components;

/// <summary>
/// Sizes an <see cref="Image"/> to its picture's own pixel size on this screen (one image pixel per screen pixel,
/// whatever DPI the file claims), shrunk to fit MaxWidth / MaxHeight with its proportions kept and never enlarged, so
/// it's never stretched or blurry. The frame around it follows. Optional rounded corners.
/// <code>&lt;Image comp:NaturalImageSize.IsEnabled="True" comp:NaturalImageSize.CornerRadius="10" MaxWidth="360" .../&gt;</code>
/// </summary>
public static class NaturalImageSize
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(NaturalImageSize), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.RegisterAttached(
        "CornerRadius", typeof(double), typeof(NaturalImageSize), new PropertyMetadata(0d));

    public static double GetCornerRadius(DependencyObject d) => (double)d.GetValue(CornerRadiusProperty);
    public static void SetCornerRadius(DependencyObject d, double value) => d.SetValue(CornerRadiusProperty, value);

    private static readonly System.ComponentModel.DependencyPropertyDescriptor SourceDescriptor =
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Image.SourceProperty, typeof(Image));

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Image image) return;
        if ((bool)e.NewValue)
        {
            image.Stretch = Stretch.Fill; // the size set below already keeps the proportions
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            image.UseLayoutRounding = true;
            image.SnapsToDevicePixels = true;
            SourceDescriptor.AddValueChanged(image, OnSourceChanged);
            image.Loaded += OnLoaded;
            image.DpiChanged += OnDpiChanged;
            Apply(image);
        }
        else
        {
            SourceDescriptor.RemoveValueChanged(image, OnSourceChanged);
            image.Loaded -= OnLoaded;
            image.DpiChanged -= OnDpiChanged;
        }
    }

    private static void OnSourceChanged(object? sender, EventArgs e)
    {
        if (sender is Image image) Apply(image);
    }

    private static void OnLoaded(object sender, RoutedEventArgs e) => Apply((Image)sender);

    private static void OnDpiChanged(object sender, DpiChangedEventArgs e) => Apply((Image)sender);

    private static void Apply(Image image)
    {
        if (image.Source is not BitmapSource bitmap)
        {
            image.ClearValue(FrameworkElement.WidthProperty);
            image.ClearValue(FrameworkElement.HeightProperty);
            return;
        }

        if (bitmap.IsDownloading)
        {
            // Web images: size them once they're in (the pixel size isn't known before).
            image.Visibility = Visibility.Hidden;
            void Done(object? s, EventArgs a)
            {
                bitmap.DownloadCompleted -= Done;
                bitmap.DownloadFailed -= Failed;
                image.Visibility = Visibility.Visible;
                if (ReferenceEquals(image.Source, bitmap)) Apply(image);
            }

            void Failed(object? s, ExceptionEventArgs a)
            {
                bitmap.DownloadCompleted -= Done;
                bitmap.DownloadFailed -= Failed;
                image.Visibility = Visibility.Visible;
            }

            bitmap.DownloadCompleted += Done;
            bitmap.DownloadFailed += Failed;
            return;
        }

        if (bitmap.PixelWidth <= 0 || bitmap.PixelHeight <= 0) return;

        var dpi = VisualTreeHelper.GetDpi(image);
        var width = bitmap.PixelWidth / dpi.DpiScaleX;
        var height = bitmap.PixelHeight / dpi.DpiScaleY;

        // Only ever smaller, both sides by the same factor.
        var scale = Math.Min(1, Math.Min(
            double.IsInfinity(image.MaxWidth) ? 1 : image.MaxWidth / width,
            double.IsInfinity(image.MaxHeight) ? 1 : image.MaxHeight / height));
        width = Math.Round(width * scale);
        height = Math.Round(height * scale);

        image.Width = width;
        image.Height = height;

        var radius = GetCornerRadius(image);
        image.Clip = radius > 0 ? new RectangleGeometry(new Rect(0, 0, width, height), radius, radius) : null;
    }
}
