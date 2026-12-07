using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClipMate.Core.Models.Configuration;
using Size = System.Windows.Size;

namespace ClipMate.App.Controls;

/// <summary>
/// Shows an image scaled to fit, at actual size with scroll bars, or stretched to fill, as ClipMate 7's Bitmap tab does
/// (issue #75). Scale keeps the mouse wheel zoom and drag to pan. The user picks the mode with the control's radio buttons,
/// which raises <see cref="ModeChanged" />; the Bitmap and Picture tabs share the one saved choice.
/// </summary>
public partial class ImageViewerControl
{
    /// <summary>
    /// Identifies the <see cref="Source" /> dependency property.
    /// </summary>
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(nameof(Source), typeof(ImageSource), typeof(ImageViewerControl),
        new PropertyMetadata(null, (d, _) => ((ImageViewerControl)d).ShowSource()));

    /// <summary>
    /// Identifies the <see cref="Mode" /> dependency property.
    /// </summary>
    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(nameof(Mode), typeof(ImageViewMode), typeof(ImageViewerControl),
        new PropertyMetadata(ImageViewMode.Scale, (d, _) => ((ImageViewerControl)d).ShowMode()));

    private bool _isShowingMode;

    public ImageViewerControl()
    {
        InitializeComponent();
        ShowMode();

        // The screen's scale is known once the control is in a window, and changes when it moves to another screen
        Loaded += (_, _) => SizeScrollImage();
        ScrollImage.DpiChanged += (_, _) => SizeScrollImage();
    }

    /// <summary>
    /// Raised when the user picks another mode with the radio buttons, after <see cref="Mode" /> changes.
    /// </summary>
    public event EventHandler? ModeChanged;

    /// <summary>
    /// Gets or sets the image shown.
    /// </summary>
    public ImageSource? Source
    {
        get => (ImageSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>
    /// Gets or sets how the image is shown.
    /// </summary>
    public ImageViewMode Mode
    {
        get => (ImageViewMode)GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    /// <summary>
    /// The size in device-independent units at which each of the image's pixels takes one pixel of a screen with the
    /// given scale, so Scroll shows it at actual size whatever its own DPI.
    /// </summary>
    internal static Size ActualSizeOf(BitmapSource bitmap, DpiScale dpi) =>
        new(bitmap.PixelWidth / dpi.DpiScaleX, bitmap.PixelHeight / dpi.DpiScaleY);

    private void ShowSource()
    {
        var source = Source;
        ScaleView.Source = source;
        ScaleView.Reset();
        ScrollImage.Source = source;
        StretchView.Source = source;
        SizeScrollImage();
        ScrollView.ScrollToHome();

        // The original's size in pixels, as ClipMate 7 shows beside its view buttons
        if (source is BitmapSource bitmap)
        {
            DimensionsText.Text = $"{bitmap.PixelWidth} × {bitmap.PixelHeight}";
            DimensionsBorder.Visibility = Visibility.Visible;
        }
        else
        {
            DimensionsText.Text = null;
            DimensionsBorder.Visibility = Visibility.Collapsed;
        }
    }

    private void SizeScrollImage()
    {
        if (ScrollImage.Source is BitmapSource bitmap)
        {
            var size = ActualSizeOf(bitmap, VisualTreeHelper.GetDpi(this));
            ScrollImage.Width = size.Width;
            ScrollImage.Height = size.Height;

            return;
        }

        ScrollImage.ClearValue(WidthProperty);
        ScrollImage.ClearValue(HeightProperty);
    }

    private void ShowMode()
    {
        var mode = Mode;
        ScaleView.Visibility = mode == ImageViewMode.Scale ? Visibility.Visible : Visibility.Collapsed;
        ScrollView.Visibility = mode == ImageViewMode.Scroll ? Visibility.Visible : Visibility.Collapsed;
        StretchView.Visibility = mode == ImageViewMode.Stretch ? Visibility.Visible : Visibility.Collapsed;

        // The handler ignores the changes made here
        _isShowingMode = true;
        try
        {
            ScaleItem.IsChecked = mode == ImageViewMode.Scale;
            ScrollItem.IsChecked = mode == ImageViewMode.Scroll;
            StretchItem.IsChecked = mode == ImageViewMode.Stretch;
        }
        finally
        {
            _isShowingMode = false;
        }
    }

    private void OnModeItemChecked(object sender, RoutedEventArgs e)
    {
        if (_isShowingMode)
            return;

        var mode = sender == ScrollItem ? ImageViewMode.Scroll
            : sender == StretchItem ? ImageViewMode.Stretch
            : ImageViewMode.Scale;

        if (mode == Mode)
            return;

        Mode = mode;
        ModeChanged?.Invoke(this, EventArgs.Empty);
    }
}