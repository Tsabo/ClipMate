using System.Runtime.InteropServices;

namespace ClipMate.UITests.Fixtures;

/// <summary>
/// Screen measurements in physical pixels, as a screen capture measures its picture, whatever the display scaling.
/// </summary>
public static partial class PhysicalScreen
{
    // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
    private const nint _perMonitorAwareV2 = -4;
    private const uint _dwmwaExtendedFrameBounds = 9;

    /// <summary>
    /// Runs <paramref name="action" /> with the calling thread per-monitor DPI aware, so the mouse and window positions
    /// it uses are physical pixels.
    /// </summary>
    public static async Task RunAsync(Func<Task> action)
    {
        var previous = SetThreadDpiAwarenessContext(_perMonitorAwareV2);
        try
        {
            await action();
        }
        finally
        {
            SetThreadDpiAwarenessContext(previous);
        }
    }

    /// <summary>
    /// The visible frame of a top-level window, without the invisible resize border. Call inside <see cref="RunAsync" />.
    /// </summary>
    public static (int Left, int Top, int Width, int Height) GetVisibleFrame(nint window)
    {
        if (DwmGetWindowAttribute(window, _dwmwaExtendedFrameBounds, out var rect, Marshal.SizeOf<Rect>()) != 0)
            throw new InvalidOperationException("Could not read the window's frame");

        return (rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll")]
    private static partial nint SetThreadDpiAwarenessContext(nint dpiContext);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint hwnd, uint attribute, out Rect value, int size);
}
