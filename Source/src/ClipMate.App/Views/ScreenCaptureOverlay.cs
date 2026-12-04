using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ClipMate.Platform.ScreenCapture;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using Image = System.Windows.Controls.Image;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace ClipMate.App.Views;

/// <summary>
/// Covers one monitor with a frozen picture of it, on which the user drags an area (Area capture) or clicks a window
/// (Object capture), as ClipMate 7 does. Selections are reported as fractions of the overlay, which are right
/// whatever scaling Windows applies to it. Escape or a right-click cancels.
/// </summary>
internal sealed class ScreenCaptureOverlay : Window
{
    private readonly bool _pickArea;
    private readonly ScreenMonitor _monitor;
    private readonly Canvas _canvas = new();
    private readonly Rectangle _selection = new()
    {
        Stroke = Brushes.Red,
        StrokeThickness = 1,
        Fill = new SolidColorBrush(Color.FromArgb(0x30, 0x00, 0x78, 0xD7)),
        Visibility = Visibility.Collapsed,
    };
    private readonly Border _sizeLabel = new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xC0, 0x00, 0x00, 0x00)),
        Padding = new Thickness(4, 1, 4, 1),
        Visibility = Visibility.Collapsed,
        Child = new TextBlock { Foreground = Brushes.White, FontSize = 12 },
    };
    private Point? _dragStart;

    public ScreenCaptureOverlay(ScreenMonitor monitor, BitmapSource picture, bool pickArea)
    {
        _monitor = monitor;
        _pickArea = pickArea;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Title = "ClipMate Screen Capture";
        Cursor = pickArea ? Cursors.Cross : Cursors.Hand;
        Background = Brushes.Black;

        _canvas.Children.Add(_selection);
        _canvas.Children.Add(_sizeLabel);
        Content = new Grid
        {
            Children =
            {
                new Image { Source = picture, Stretch = Stretch.Fill },
                _canvas,
            },
        };

        SourceInitialized += (_, _) => CoverMonitor();
        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        MouseRightButtonUp += (_, _) => Cancelled?.Invoke();
        KeyDown += OnKeyDown;
    }

    /// <summary>
    /// The area dragged (Area capture), as fractions of the overlay.
    /// </summary>
    public event Action<ScreenMonitor, Rect>? AreaSelected;

    /// <summary>
    /// The point clicked (Object capture), as fractions of the overlay.
    /// </summary>
    public event Action<ScreenMonitor, Point>? PointPicked;

    /// <summary>
    /// The user cancelled the capture.
    /// </summary>
    public event Action? Cancelled;

    // Placed in the coordinates ClipMate's windows use, so it covers the monitor whatever its scaling
    private void CoverMonitor()
    {
        var bounds = _monitor.WindowBounds;
        PInvoke.SetWindowPos(new HWND(new WindowInteropHelper(this).Handle), new HWND(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        e.Handled = true;
        Cancelled?.Invoke();
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_pickArea)
            return;

        _dragStart = e.GetPosition(_canvas);
        CaptureMouse();
        UpdateSelection(_dragStart.Value);
        _selection.Visibility = Visibility.Visible;
        _sizeLabel.Visibility = Visibility.Visible;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragStart != null)
            UpdateSelection(e.GetPosition(_canvas));
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var position = e.GetPosition(_canvas);
        if (!_pickArea)
        {
            PointPicked?.Invoke(_monitor, new Point(position.X / ActualWidth, position.Y / ActualHeight));

            return;
        }

        if (_dragStart is not { } start)
            return;

        _dragStart = null;
        ReleaseMouseCapture();
        var area = ScreenGeometry.Normalize(start, position);
        AreaSelected?.Invoke(_monitor, new Rect(area.X / ActualWidth, area.Y / ActualHeight, area.Width / ActualWidth, area.Height / ActualHeight));
    }

    private void UpdateSelection(Point current)
    {
        var area = ScreenGeometry.Normalize(_dragStart ?? current, current);
        Canvas.SetLeft(_selection, area.X);
        Canvas.SetTop(_selection, area.Y);
        _selection.Width = area.Width;
        _selection.Height = area.Height;

        // The size the clip will have, in the picture's own pixels
        var physical = ScreenGeometry.FromFraction(_monitor.PhysicalBounds,
            new Rect(area.X / ActualWidth, area.Y / ActualHeight, area.Width / ActualWidth, area.Height / ActualHeight));
        ((TextBlock)_sizeLabel.Child).Text = $"{physical.Width} × {physical.Height}";
        Canvas.SetLeft(_sizeLabel, area.X);
        Canvas.SetTop(_sizeLabel, area.Bottom + 4 + 20 < ActualHeight ? area.Bottom + 4 : Math.Max(0, area.Y - 24));
    }
}
