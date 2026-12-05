namespace ClipMate.Core.Models;

/// <summary>
/// What a screen capture takes, one per command of ClipMate 7's Edit > Screen Capture menu.
/// </summary>
public enum ScreenCaptureKind
{
    /// <summary>
    /// A rectangle dragged on a frozen picture of the screen.
    /// </summary>
    Area,

    /// <summary>
    /// The window or control clicked on a frozen picture of the screen, such as a browser's page without its toolbar.
    /// </summary>
    Object,

    /// <summary>
    /// Every monitor together, as the PrintScreen key takes.
    /// </summary>
    Desktop,

    /// <summary>
    /// The monitor ClipMate is on.
    /// </summary>
    CurrentScreen,

    /// <summary>
    /// The monitor ClipMate is on, with the mouse pointer drawn where it is.
    /// </summary>
    CurrentScreenWithCursor,

    /// <summary>
    /// One monitor, by its number.
    /// </summary>
    Monitor,
}
