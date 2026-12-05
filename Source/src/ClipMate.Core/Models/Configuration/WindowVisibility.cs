namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// What a window does when ClipMate loses focus (ClipMate 7's View > Visibility).
/// </summary>
public enum WindowVisibility
{
    /// <summary>
    /// Behaves like any other window: other programs can cover it.
    /// </summary>
    Normal,

    /// <summary>
    /// Stays on top of other windows, and turns transparent while ClipMate doesn't have focus if
    /// <see cref="WindowVisibilityConfiguration.Alpha" /> is set below opaque.
    /// </summary>
    AlwaysOnTop,

    /// <summary>
    /// Hides when you switch to another program.
    /// </summary>
    AutoHide,
}
