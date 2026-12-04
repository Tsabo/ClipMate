using System.Windows;
using System.Windows.Media.Imaging;

namespace ClipMate.Platform.ScreenCapture;

/// <summary>
/// Takes pictures of the screen at full resolution on every monitor, whatever its scaling.
/// </summary>
public interface IScreenGrabber
{
    /// <summary>
    /// The monitors, in the order Windows lists them.
    /// </summary>
    IReadOnlyList<ScreenMonitor> GetMonitors();

    /// <summary>
    /// The whole desktop across every monitor, in physical pixels.
    /// </summary>
    Int32Rect GetVirtualScreenBounds();

    /// <summary>
    /// The monitor that shows most of <paramref name="window" />, or null when the window is gone.
    /// </summary>
    ScreenMonitor? GetMonitorOfWindow(nint window);

    /// <summary>
    /// A frozen picture of <paramref name="bounds" /> (physical pixels), with the mouse pointer drawn on it when
    /// <paramref name="includeCursor" /> is set.
    /// </summary>
    BitmapSource Capture(Int32Rect bounds, bool includeCursor = false);

    /// <summary>
    /// The bounds (physical pixels) of the window or control under a physical point, as Object capture picks it: the
    /// innermost window, so a browser's page area rather than the whole browser. Null when there is none.
    /// </summary>
    /// <param name="x">The point's physical x.</param>
    /// <param name="y">The point's physical y.</param>
    /// <param name="ignore">Top-level windows to look through, such as the overlays Object capture is picked on.</param>
    Int32Rect? GetWindowBoundsAt(int x, int y, IReadOnlySet<nint>? ignore = null);
}
