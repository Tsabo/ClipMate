using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ClipMate.Platform.Helpers;

/// <summary>
/// The Win32 calls behind View > Visibility: items on a window's system menu, and the alpha blending ClipMate 7 uses
/// for a transparent Always On Top window.
/// </summary>
public static class WindowVisibilityInterop
{
    private const int _wsExLayered = 0x80000;

    /// <summary>
    /// Adds a separator and then <paramref name="items" /> to the end of the window's system menu.
    /// </summary>
    /// <returns>False when the window has no system menu.</returns>
    public static unsafe bool AppendSystemMenuItems(nint window, IReadOnlyList<(uint Id, string Text)> items)
    {
        var menu = PInvoke.GetSystemMenu(new HWND(window), false);
        if (menu.IsNull)
            return false;

        PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, default(PCWSTR));
        foreach (var (id, text) in items)
        {
            fixed (char* pointer = text)
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, id, new PCWSTR(pointer));
        }

        return true;
    }

    /// <summary>
    /// Checks or unchecks an item added with <see cref="AppendSystemMenuItems" />.
    /// </summary>
    public static void CheckSystemMenuItem(nint window, uint id, bool isChecked)
    {
        var menu = PInvoke.GetSystemMenu(new HWND(window), false);
        if (menu.IsNull)
            return;

        var flags = MENU_ITEM_FLAGS.MF_BYCOMMAND | (isChecked ? MENU_ITEM_FLAGS.MF_CHECKED : MENU_ITEM_FLAGS.MF_UNCHECKED);
        _ = PInvoke.CheckMenuItem(menu, id, (uint)flags);
    }

    /// <summary>
    /// For WM_STYLECHANGING on the extended style: puts the layered style back into the new style. WPF takes it off a
    /// window that isn't <c>AllowsTransparency</c>, so a window being made transparent keeps it this way.
    /// </summary>
    /// <param name="styleStruct">The message's lParam, a STYLESTRUCT.</param>
    public static void KeepLayeredStyle(nint styleStruct)
    {
        // STYLESTRUCT: DWORD styleOld, DWORD styleNew
        var styleNew = Marshal.ReadInt32(styleStruct, sizeof(int));
        Marshal.WriteInt32(styleStruct, sizeof(int), styleNew | _wsExLayered);
    }

    /// <summary>
    /// Makes the window see-through at <paramref name="alpha" /> (0 invisible, 255 opaque), or opaque again for null.
    /// </summary>
    /// <returns>False when Windows refused.</returns>
    public static bool SetAlpha(nint window, byte? alpha)
    {
        var hwnd = new HWND(window);
        var style = PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        if (alpha is not { } value)
        {
            // A plain window again, as ClipMate 7 turns AlphaBlend off, rather than a layered one at full alpha
            _ = PInvoke.SetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style & ~_wsExLayered);

            return true;
        }

        _ = PInvoke.SetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style | _wsExLayered);

        return PInvoke.SetLayeredWindowAttributes(hwnd, new COLORREF(0), value, LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
    }
}
