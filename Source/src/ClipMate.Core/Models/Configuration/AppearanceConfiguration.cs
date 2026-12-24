namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// Configuration settings for application appearance/theming.
/// </summary>
public class AppearanceConfiguration
{
    /// <summary>
    /// Gets or sets the application-wide UI theme.
    /// </summary>
    public AppTheme AppTheme { get; set; } = AppTheme.Light;

    /// <summary>
    /// Gets or sets whether the Monaco editor theme automatically follows <see cref="AppTheme" />.
    /// When true, the Monaco editor theme is kept in sync with the app theme and the manual
    /// editor theme picker is disabled.
    /// </summary>
    public bool MonacoThemeFollowsAppTheme { get; set; } = true;

    /// <summary>
    /// Gets or sets whether the tray icon's tooltip shows the Current Clip's title or the current collection.
    /// </summary>
    public SystemTrayHint SystemTrayHint { get; set; } = SystemTrayHint.ClipTitle;

    /// <summary>
    /// Gets or sets whether a popup next to the tray shows the clip the Scroll Next / Previous hotkeys reach
    /// (ClipMate 7's <c>SysTrayScrollBalloon</c>).
    /// </summary>
    public bool ShowClipWhenScrollingWithHotkeys { get; set; } = true;

    /// <summary>
    /// Gets or sets whether hovering over a clip in the ClipList shows the start of its text (ClipMate 7's
    /// <c>ClipHint</c>), rather than only its title.
    /// </summary>
    public bool ShowClipHint { get; set; } = true;

    /// <summary>
    /// Gets or sets the font of the ClipList, or empty for the same font as the other controls.
    /// </summary>
    public string ClipListFontFamily { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the ClipList font size in points, used with <see cref="ClipListFontFamily" />.
    /// </summary>
    public double ClipListFontSize { get; set; } = 9;

    /// <summary>
    /// Gets or sets the font of every other control (menus, trees, dialogs), or empty for the theme's font.
    /// The clip editor and printing have fonts of their own.
    /// </summary>
    public string ControlsFontFamily { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the controls font size in points, used with <see cref="ControlsFontFamily" />.
    /// </summary>
    public double ControlsFontSize { get; set; } = 9;
}
