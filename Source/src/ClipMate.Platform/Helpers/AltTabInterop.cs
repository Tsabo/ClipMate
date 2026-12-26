using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ClipMate.Platform.Helpers;

/// <summary>
/// Keeps a window that the user never sees, but that has to be shown, out of the Alt+Tab list.
/// </summary>
public static class AltTabInterop
{
    private const int _wsExToolWindow = 0x80;
    private const int _wsExAppWindow = 0x40000;

    /// <summary>
    /// Makes the window a tool window, which Windows leaves out of Alt+Tab and Task View. Leaving it off the taskbar
    /// (<c>ShowInTaskbar="False"</c>) isn't enough for that.
    /// </summary>
    public static void HideFromAltTab(nint window)
    {
        var hwnd = new HWND(window);
        var style = PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        _ = PInvoke.SetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, (style | _wsExToolWindow) & ~_wsExAppWindow);
    }
}
