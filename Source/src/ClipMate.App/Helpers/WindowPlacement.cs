using ClipMate.Core.Models.Configuration;
using ClipMate.Platform.ScreenCapture;

namespace ClipMate.App.Helpers;

/// <summary>
/// Saves a window's position, size and state and puts it back the next time ClipMate starts.
/// A position on a monitor that is no longer there is not restored, so the window can't open where it can't be seen.
/// </summary>
public static class WindowPlacement
{
    // How much of the window's top edge must be on a monitor for it to be dragged back: about a title bar
    private const double _minimumVisibleWidth = 100;
    private const double _titleBarHeight = 30;

    /// <summary>
    /// Puts <paramref name="window" /> where <paramref name="saved" /> says, before it is first shown. Leaves it as the
    /// XAML places it when nothing is saved, or when the saved place is on none of <paramref name="monitors" />.
    /// </summary>
    /// <param name="window">The window, not yet shown.</param>
    /// <param name="saved">The saved place.</param>
    /// <param name="monitors">The monitors' areas, in device-independent units.</param>
    /// <returns>Whether the window was moved to the saved place.</returns>
    public static bool Restore(Window window, WindowStateConfiguration saved, IReadOnlyCollection<Rect> monitors)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(monitors);

        if (saved is not { Left: { } left, Top: { } top, Width: { } width, Height: { } height } || width <= 0 || height <= 0)
            return false;

        width = Math.Max(width, window.MinWidth);
        height = Math.Max(height, window.MinHeight);
        if (!IsOnAMonitor(new Rect(left, top, width, height), monitors))
            return false;

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = left;
        window.Top = top;
        window.Width = width;
        window.Height = height;

        // Maximized on the monitor the normal position is on; a window is never put back minimized
        if (Enum.TryParse<WindowState>(saved.WindowState, out var state) && state == WindowState.Maximized)
            window.WindowState = WindowState.Maximized;

        return true;
    }

    /// <summary>
    /// Saves where <paramref name="window" /> is into <paramref name="saved" />: its normal position and size even
    /// while it is maximized or minimized, so it comes back to them when restored.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="saved">Where to save it.</param>
    /// <param name="shownState">
    /// The state it is shown in, Normal or Maximized: a window minimized or hidden to the tray still knows which.
    /// </param>
    public static void Save(Window window, WindowStateConfiguration saved, WindowState shownState)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(saved);

        var bounds = window.WindowState == WindowState.Normal
            ? new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight)
            : window.RestoreBounds;

        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0 || double.IsNaN(bounds.Left) || double.IsNaN(bounds.Top))
            return;

        saved.Left = bounds.Left;
        saved.Top = bounds.Top;
        saved.Width = bounds.Width;
        saved.Height = bounds.Height;
        saved.WindowState = shownState == WindowState.Maximized
            ? nameof(WindowState.Maximized)
            : nameof(WindowState.Normal);
    }

    /// <summary>
    /// Whether enough of <paramref name="bounds" />' title bar is on one of <paramref name="monitors" /> to drag it.
    /// </summary>
    public static bool IsOnAMonitor(Rect bounds, IEnumerable<Rect> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitors);

        var titleBar = new Rect(bounds.Left, bounds.Top, bounds.Width, Math.Min(_titleBarHeight, bounds.Height));
        var needed = Math.Min(_minimumVisibleWidth, bounds.Width);

        return monitors.Any(p =>
        {
            var visible = Rect.Intersect(titleBar, p);
            return !visible.IsEmpty && visible.Width >= needed && visible.Height > 0;
        });
    }

    /// <summary>
    /// The monitors in device-independent units, as WPF windows are placed. ClipMate's windows share one scale, the
    /// main monitor's, so each monitor is scaled as the main one is.
    /// </summary>
    public static IReadOnlyList<Rect> MonitorsInUnits(IScreenGrabber screens)
    {
        ArgumentNullException.ThrowIfNull(screens);

        var monitors = screens.GetMonitors();
        var primary = monitors.FirstOrDefault(p => p.IsPrimary) ?? monitors.FirstOrDefault();
        if (primary == null || primary.WindowBounds.Width <= 0 || SystemParameters.PrimaryScreenWidth <= 0)
            return [];

        var scale = primary.WindowBounds.Width / SystemParameters.PrimaryScreenWidth;

        return
        [
            .. monitors.Select(p => new Rect(p.WindowBounds.X / scale, p.WindowBounds.Y / scale,
                p.WindowBounds.Width / scale, p.WindowBounds.Height / scale)),
        ];
    }
}
