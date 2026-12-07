using System.Windows.Input;
using System.Windows.Interop;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace ClipMate.App.Helpers;

/// <summary>
/// Puts a main window away when Esc is pressed, as ClipMate 7's Classic and Explorer windows do (issue #75).
/// </summary>
/// <remarks>
/// Call it from the window's KeyDown, so that whatever uses Esc first (shortcut mode in the ClipList, an in-place edit,
/// an open dropdown) marks the key handled and the window stays. The clip editor is a WebView2, which hands keys to WPF
/// before Monaco sees them, so an Esc from inside a hosted window is left alone for the editor's find box and
/// suggestions.
/// </remarks>
public static class WindowEscapeKey
{
    /// <summary>
    /// Runs <paramref name="hideWindow" /> and marks the key handled when it is a plain Esc that no control used and that
    /// didn't come from a hosted window.
    /// </summary>
    /// <returns>Whether the window was put away.</returns>
    public static bool Handle(KeyEventArgs e, Action hideWindow)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(hideWindow);

        if (e.Handled || e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None)
            return false;

        if (IsFromHostedWindow(e.OriginalSource as DependencyObject))
            return false;

        hideWindow();
        e.Handled = true;
        return true;
    }

    /// <summary>
    /// Whether the key came from inside a hosted window, such as the WebView2 the clip editor runs in.
    /// </summary>
    internal static bool IsFromHostedWindow(DependencyObject? source)
    {
        for (var element = source; element != null; element = ClipDeleteKey.GetParent(element))
        {
            if (element is HwndHost)
                return true;
        }

        return false;
    }
}
