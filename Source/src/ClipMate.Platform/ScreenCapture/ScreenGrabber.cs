using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;
using Point = System.Drawing.Point;

namespace ClipMate.Platform.ScreenCapture;

/// <summary>
/// <see cref="IScreenGrabber" /> using GDI, as ClipMate 7's screen capture component does: <c>BitBlt</c> from the
/// screen, the pointer drawn from <c>GetCursorInfo</c>, the window under a point as <c>WindowFromPoint</c> finds it. Every
/// measurement is taken per-monitor DPI aware.
/// </summary>
public sealed class ScreenGrabber : IScreenGrabber
{
    // CAPTUREBLT: include layered (semi-transparent) windows, as PrintScreen does
    private const ROP_CODE _copyWithLayeredWindows = ROP_CODE.SRCCOPY | ROP_CODE.CAPTUREBLT;

    /// <inheritdoc />
    public IReadOnlyList<ScreenMonitor> GetMonitors()
    {
        // Listed twice: once as ClipMate's windows see them (to place an overlay), once physically (to cut a picture)
        var windowBounds = EnumerateMonitors();
        List<(Int32Rect Bounds, bool IsPrimary)> physical;
        using (PerMonitorDpiScope.Enter())
        {
            physical = EnumerateMonitors();
        }

        return
        [
            .. physical.Select((p, i) => new ScreenMonitor(p.Bounds, i < windowBounds.Count
                ? windowBounds[i].Bounds
                : p.Bounds, p.IsPrimary)),
        ];
    }

    /// <inheritdoc />
    public Int32Rect GetVirtualScreenBounds()
    {
        using var dpi = PerMonitorDpiScope.Enter();

        return new Int32Rect(PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN), PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN),
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN), PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN));
    }

    /// <inheritdoc />
    public ScreenMonitor? GetMonitorOfWindow(nint window)
    {
        if (window == 0)
            return null;

        HMONITOR monitor;
        using (PerMonitorDpiScope.Enter())
        {
            monitor = PInvoke.MonitorFromWindow(new HWND(window), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONULL);
        }

        if (monitor.IsNull)
            return null;

        var monitors = GetMonitors();
        var physical = GetPhysicalBounds(monitor);

        return monitors.FirstOrDefault(p => p.PhysicalBounds == physical);
    }

    /// <inheritdoc />
    public BitmapSource Capture(Int32Rect bounds, bool includeCursor = false)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(bounds), bounds, "The area to capture is empty.");

        using var dpi = PerMonitorDpiScope.Enter();

        var screen = PInvoke.GetDC(HWND.Null);
        if (screen.IsNull)
            throw new InvalidOperationException("Could not read the screen.");

        HDC memory = default;
        HBITMAP bitmap = default;
        try
        {
            memory = PInvoke.CreateCompatibleDC(screen);
            bitmap = PInvoke.CreateCompatibleBitmap(screen, bounds.Width, bounds.Height);
            if (memory.IsNull || bitmap.IsNull)
                throw new InvalidOperationException("Could not create a picture of the screen.");

            var previous = PInvoke.SelectObject(memory, bitmap);
            try
            {
                if (!PInvoke.BitBlt(memory, 0, 0, bounds.Width, bounds.Height, screen, bounds.X, bounds.Y, _copyWithLayeredWindows))
                    throw new InvalidOperationException($"Could not copy the screen (error {Marshal.GetLastWin32Error()}).");

                if (includeCursor)
                    DrawCursor(memory, bounds);
            }
            finally
            {
                PInvoke.SelectObject(memory, previous);
            }

            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, nint.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();

            return image;
        }
        finally
        {
            if (!bitmap.IsNull)
                PInvoke.DeleteObject(bitmap);

            if (!memory.IsNull)
                PInvoke.DeleteDC(memory);

            _ = PInvoke.ReleaseDC(HWND.Null, screen);
        }
    }

    /// <inheritdoc />
    public Int32Rect? GetWindowBoundsAt(int x, int y, IReadOnlySet<nint>? ignore = null)
    {
        using var dpi = PerMonitorDpiScope.Enter();

        // As WindowFromPoint finds it, but able to look through the overlays the point is picked on
        var point = new Point(x, y);
        var topLevel = FindTopLevelWindowAt(point, ignore);
        if (topLevel.IsNull)
            return null;

        var window = topLevel;
        while (true)
        {
            var client = point;
            if (!PInvoke.ScreenToClient(window, ref client))
                break;

            var child = PInvoke.ChildWindowFromPointEx(window, client, CWP_FLAGS.CWP_SKIPINVISIBLE | CWP_FLAGS.CWP_SKIPTRANSPARENT);
            if (child.IsNull || child == window)
                break;

            window = child;
        }

        // A top-level window's visible frame leaves out the invisible resize border Windows 10 and later add
        if (window == topLevel && GetVisibleFrame(window) is { } frame)
            return frame;

        return GetWindowBounds(window);
    }

    // The front-most visible top-level window whose frame holds the point
    private static HWND FindTopLevelWindowAt(Point point, IReadOnlySet<nint>? ignore)
    {
        for (var window = PInvoke.GetTopWindow(HWND.Null); !window.IsNull; window = PInvoke.GetWindow(window, GET_WINDOW_CMD.GW_HWNDNEXT))
        {
            if (ignore?.Contains(window) == true || !PInvoke.IsWindowVisible(window) || PInvoke.IsIconic(window) || IsCloaked(window) || IsClickThrough(window))
                continue;

            if ((GetVisibleFrame(window) ?? GetWindowBounds(window)) is { } bounds &&
                point.X >= bounds.X && point.X < bounds.X + bounds.Width && point.Y >= bounds.Y && point.Y < bounds.Y + bounds.Height)
                return window;
        }

        return HWND.Null;
    }

    private static Int32Rect? GetWindowBounds(HWND window) =>
        PInvoke.GetWindowRect(window, out var rect) && rect.right > rect.left && rect.bottom > rect.top
            ? new Int32Rect(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top)
            : null;

    // Windows on another virtual desktop, and suspended Store apps, are visible but not on the screen
    private static unsafe bool IsCloaked(HWND window)
    {
        uint cloaked;

        return PInvoke.DwmGetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint)).Succeeded && cloaked != 0;
    }

    // Layered and transparent: the mouse passes through it, as it does for WindowFromPoint
    private static bool IsClickThrough(HWND window)
    {
        const int layered = 0x80000;
        const int transparent = 0x20;
        var style = PInvoke.GetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);

        return (style & (layered | transparent)) == (layered | transparent);
    }

    private static unsafe Int32Rect? GetVisibleFrame(HWND window)
    {
        RECT rect;
        if (PInvoke.DwmGetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &rect, (uint)sizeof(RECT)).Failed)
            return null;

        return rect.right > rect.left && rect.bottom > rect.top
            ? new Int32Rect(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top)
            : null;
    }

    private static unsafe void DrawCursor(HDC target, Int32Rect bounds)
    {
        var info = new CURSORINFO { cbSize = (uint)sizeof(CURSORINFO) };
        if (!PInvoke.GetCursorInfo(ref info) || (info.flags & CURSORINFO_FLAGS.CURSOR_SHOWING) == 0 || info.hCursor.IsNull)
            return;

        // The pointer is drawn with its hot spot (the tip of an arrow) where the mouse is
        var hotSpotX = 0;
        var hotSpotY = 0;
        ICONINFO iconInfo;
        if (PInvoke.GetIconInfo(new HICON(info.hCursor.Value), &iconInfo))
        {
            hotSpotX = (int)iconInfo.xHotspot;
            hotSpotY = (int)iconInfo.yHotspot;
            if (!iconInfo.hbmMask.IsNull)
                PInvoke.DeleteObject(iconInfo.hbmMask);

            if (!iconInfo.hbmColor.IsNull)
                PInvoke.DeleteObject(iconInfo.hbmColor);
        }

        PInvoke.DrawIconEx(target, info.ptScreenPos.X - bounds.X - hotSpotX, info.ptScreenPos.Y - bounds.Y - hotSpotY, new HICON(info.hCursor.Value),
            0, 0, 0, HBRUSH.Null, DI_FLAGS.DI_NORMAL);
    }

    private static unsafe List<(Int32Rect Bounds, bool IsPrimary)> EnumerateMonitors()
    {
        var monitors = new List<HMONITOR>();
        MONITORENUMPROC collect = (monitor, _, _, _) =>
        {
            monitors.Add(monitor);

            return true;
        };

        PInvoke.EnumDisplayMonitors(HDC.Null, null, collect, default);
        GC.KeepAlive(collect);

        return monitors.Select(p => (GetBounds(p, out var isPrimary), isPrimary)).ToList();
    }

    private static Int32Rect GetPhysicalBounds(HMONITOR monitor)
    {
        using var dpi = PerMonitorDpiScope.Enter();

        return GetBounds(monitor, out var _);
    }

    private static unsafe Int32Rect GetBounds(HMONITOR monitor, out bool isPrimary)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!PInvoke.GetMonitorInfo(monitor, ref info))
        {
            isPrimary = false;

            return Int32Rect.Empty;
        }

        // MONITORINFOF_PRIMARY
        isPrimary = (info.dwFlags & 1) != 0;
        var rect = info.rcMonitor;

        return new Int32Rect(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);
    }
}
