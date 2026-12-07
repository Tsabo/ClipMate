using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using TextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;

namespace ClipMate.App.Helpers;

/// <summary>
/// Runs the Delete clips command from the Delete key, unless the key was meant for text being edited.
/// </summary>
/// <remarks>
/// A window-level <see cref="KeyBinding" /> for Delete also catches the key when the clip editor has focus: the Monaco
/// editor lives in a WebView2, which hands the key to WPF first, and the binding then handles it and asks to delete the
/// whole clip (issue #65). WPF text boxes handle Delete themselves before it bubbles here; a hosted window (WebView2) does
/// not, so a Delete from inside one is left alone and goes back to the editor.
/// </remarks>
public static class ClipDeleteKey
{
    /// <summary>
    /// Call from a window's KeyDown handler. Runs <paramref name="deleteCommand" /> and marks the key handled when it is a
    /// plain Delete that no control used and that didn't come from a text editor.
    /// </summary>
    public static void Handle(KeyEventArgs e, ICommand deleteCommand)
    {
        if (e.Handled || e.Key != Key.Delete || Keyboard.Modifiers != ModifierKeys.None)
            return;

        if (IsFromTextEditor(e.OriginalSource as DependencyObject))
            return;

        if (!deleteCommand.CanExecute(null))
            return;

        deleteCommand.Execute(null);
        e.Handled = true;
    }

    /// <summary>
    /// Whether the key came from inside a control that edits text: a WebView2 or other hosted window (the Monaco editor),
    /// a text box, or a password box.
    /// </summary>
    internal static bool IsFromTextEditor(DependencyObject? source)
    {
        for (var element = source; element != null; element = GetParent(element))
        {
            if (element is HwndHost or TextBoxBase or PasswordBox)
                return true;
        }

        return false;
    }

    /// <summary>
    /// The element's parent in the visual tree, or in the logical tree where it has no visual parent.
    /// </summary>
    internal static DependencyObject? GetParent(DependencyObject element) =>
        element is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element)
            : LogicalTreeHelper.GetParent(element);
}
