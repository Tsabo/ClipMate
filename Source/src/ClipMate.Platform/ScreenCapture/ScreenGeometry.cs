using System.Windows;
using Point = System.Windows.Point;

namespace ClipMate.Platform.ScreenCapture;

/// <summary>
/// Rectangle arithmetic for screen capture, in physical pixels unless a name says otherwise.
/// </summary>
public static class ScreenGeometry
{
    /// <summary>
    /// The part of <paramref name="monitor" /> that a selection on its overlay covers. The selection is given as a
    /// fraction of the overlay's size (0 to 1), so it is right whatever scaling Windows applies to the overlay.
    /// </summary>
    public static Int32Rect FromFraction(Int32Rect monitor, Rect fraction)
    {
        var left = monitor.X + (int)Math.Round(Math.Clamp(fraction.Left, 0, 1) * monitor.Width);
        var top = monitor.Y + (int)Math.Round(Math.Clamp(fraction.Top, 0, 1) * monitor.Height);
        var right = monitor.X + (int)Math.Round(Math.Clamp(fraction.Right, 0, 1) * monitor.Width);
        var bottom = monitor.Y + (int)Math.Round(Math.Clamp(fraction.Bottom, 0, 1) * monitor.Height);

        return new Int32Rect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// The physical point under a point on a monitor's overlay, given as a fraction of the overlay's size.
    /// </summary>
    public static (int X, int Y) PointFromFraction(Int32Rect monitor, Point fraction) =>
        (monitor.X + (int)Math.Min(monitor.Width - 1, Math.Floor(Math.Clamp(fraction.X, 0, 1) * monitor.Width)),
            monitor.Y + (int)Math.Min(monitor.Height - 1, Math.Floor(Math.Clamp(fraction.Y, 0, 1) * monitor.Height)));

    /// <summary>
    /// Where physical <paramref name="bounds" /> fall on a monitor's overlay, as fractions of the overlay, cut to the
    /// monitor. Null when they are not on it.
    /// </summary>
    public static Rect? ToFraction(Int32Rect monitor, Int32Rect bounds) =>
        Intersect(monitor, bounds) is { } part
            ? new Rect((double)(part.X - monitor.X) / monitor.Width, (double)(part.Y - monitor.Y) / monitor.Height,
                (double)part.Width / monitor.Width, (double)part.Height / monitor.Height)
            : null;

    /// <summary>
    /// The rectangle a drag from <paramref name="start" /> to <paramref name="end" /> covers, whichever way it went.
    /// </summary>
    public static Rect Normalize(Point start, Point end) =>
        new(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));

    /// <summary>
    /// The overlap of two rectangles, or null when they don't overlap.
    /// </summary>
    private static Int32Rect? Intersect(Int32Rect a, Int32Rect b)
    {
        var left = Math.Max(a.X, b.X);
        var top = Math.Max(a.Y, b.Y);
        var right = Math.Min(a.X + a.Width, b.X + b.Width);
        var bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);

        return right > left && bottom > top
            ? new Int32Rect(left, top, right - left, bottom - top)
            : null;
    }

    /// <summary>
    /// <paramref name="bounds" /> relative to <paramref name="origin" />, for cutting it out of a picture of
    /// <paramref name="origin" />; null when they don't overlap.
    /// </summary>
    public static Int32Rect? RelativeTo(Int32Rect bounds, Int32Rect origin) =>
        Intersect(bounds, origin) is { } overlap
            ? overlap with { X = overlap.X - origin.X, Y = overlap.Y - origin.Y }
            : null;
}
