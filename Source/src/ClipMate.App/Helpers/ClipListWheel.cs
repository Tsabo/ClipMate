using ModifierKeys = System.Windows.Input.ModifierKeys;

namespace ClipMate.App.Helpers;

/// <summary>
/// What the mouse wheel does over the clip list.
/// </summary>
public static class ClipListWheel
{
    /// <summary>
    /// Whether the wheel selects the previous or next clip rather than scrolling. Ctrl or Shift does the other of the two, as in
    /// ClipMate 7.
    /// </summary>
    public static bool SelectsClip(bool mousewheelSelectsClip, ModifierKeys modifiers) =>
        mousewheelSelectsClip != ((modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0);

    /// <summary>
    /// The row to select from <paramref name="current" />, stopping at both ends of the list.
    /// </summary>
    public static int NextRow(int current, int delta, int rowCount) => Math.Clamp(delta > 0
        ? current - 1
        : current + 1, 0, Math.Max(0, rowCount - 1));
}
