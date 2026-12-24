using System.Windows.Input;

namespace ClipMate.App.Helpers;

/// <summary>
/// The keys of the text editor's find box that ClipMate's windows use for something else.
/// </summary>
/// <remarks>
/// The editor is a WebView2, which hands keys to WPF before Monaco sees them, so a window's own shortcuts would win even
/// while someone types in the editor.
/// </remarks>
public static class EditorFindKey
{
    /// <summary>
    /// The Monaco action a key pressed in the editor runs, or null when the key isn't one the editor takes for itself.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys held down.</param>
    /// <param name="isFindOpen">Whether the find box is open, as most of its keys mean nothing without it.</param>
    public static string? GetAction(Key key, ModifierKeys modifiers, bool isFindOpen) => (key, modifiers, isFindOpen) switch
    {
        (Key.F, ModifierKeys.Control, _) => "actions.find",
        (Key.R, ModifierKeys.Alt, true) => "toggleFindRegex",
        (Key.Enter, ModifierKeys.Alt, true) => "editor.action.selectAllMatches",
        _ => null,
    };
}
