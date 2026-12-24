using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace ClipMate.Platform.Helpers;

/// <summary>
/// The monitor a window is on.
/// </summary>
public static class MonitorInterop
{
    /// <summary>
    /// Gets the top and bottom, in pixels, of the part of a window's monitor that the taskbar leaves free, or null when
    /// Windows can't say.
    /// </summary>
    public static (int Top, int Bottom)? GetWorkArea(nint window)
    {
        var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        var monitor = PInvoke.MonitorFromWindow(new HWND(window), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        return PInvoke.GetMonitorInfo(monitor, ref info)
            ? (info.rcWork.top, info.rcWork.bottom)
            : null;
    }
}
