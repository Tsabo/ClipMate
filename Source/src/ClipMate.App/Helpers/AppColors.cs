using System.Windows.Media;
using ClipMate.Core.Models.Configuration;
using Color = System.Windows.Media.Color;

namespace ClipMate.App.Helpers;

/// <summary>
/// The few colors ClipMate sets itself rather than taking from the DevExpress theme, in a shade for each
/// <see cref="AppTheme" />. XAML uses them as dynamic resources, so a theme change in Options recolors open windows.
/// </summary>
public static class AppColors
{
    /// <summary>
    /// Resource key of the text color of a collection that takes no new clips, such as Safe or the Trashcan.
    /// ClipMate 7 shows them in maroon, which is too dark to read on a dark background.
    /// </summary>
    public const string ReadOnlyCollectionForegroundKey = "ReadOnlyCollectionForegroundBrush";

    /// <summary>
    /// Resource key of the text color of a warning, such as the encryption password warning.
    /// </summary>
    public const string WarningForegroundKey = "WarningForegroundBrush";

    /// <summary>
    /// Resource key of the background of an info panel, such as the About window's attribution note.
    /// </summary>
    public const string PanelBackgroundKey = "PanelBackgroundBrush";

    /// <summary>
    /// Resource key of the border of an info panel or a bar set apart from the window, such as the icon picker's
    /// category bar.
    /// </summary>
    public const string PanelBorderKey = "PanelBorderBrush";

    /// <summary>
    /// Resource key of the background of a read-only field, such as the IDs in Clip Properties.
    /// </summary>
    public const string ReadOnlyFieldBackgroundKey = "ReadOnlyFieldBackgroundBrush";

    /// <summary>
    /// Resource key of the background of a list drawn on a field's background, such as Clip Properties' data formats.
    /// </summary>
    public const string ListBackgroundKey = "ListBackgroundBrush";

    /// <summary>
    /// Resource key of ClipMate's blue, as in the About window's title.
    /// </summary>
    public const string AccentForegroundKey = "AccentForegroundBrush";

    /// <summary>
    /// Resource key of the text color of a link.
    /// </summary>
    public const string LinkForegroundKey = "LinkForegroundBrush";

    // A soft red that reads well on a dark background: Visual Studio Code's error text color in its dark theme.
    private static readonly Color DarkThemeRed = Color.FromRgb(0xF4, 0x87, 0x71);

    // Grays of Visual Studio 2019 Dark, the DevExpress dark theme, and the clip editor's background (vs-dark)
    private static readonly Color DarkThemePanel = Color.FromRgb(0x33, 0x33, 0x37);
    private static readonly Color DarkThemePanelBorder = Color.FromRgb(0x3F, 0x3F, 0x46);
    private static readonly Color DarkThemeReadOnlyField = Color.FromRgb(0x2A, 0x2A, 0x2C);
    private static readonly Color DarkThemeList = Color.FromRgb(0x1E, 0x1E, 0x1E);

    // Blues that read well on a dark background: Visual Studio Code's keyword and link colors in its dark theme
    private static readonly Color DarkThemeAccent = Color.FromRgb(0x56, 0x9C, 0xD6);
    private static readonly Color DarkThemeLink = Color.FromRgb(0x37, 0x94, 0xFF);

    // The light theme keeps the colors these places have always had
    private static readonly Color LightThemeReadOnlyField = Color.FromRgb(0xF5, 0xF5, 0xF5);
    private static readonly Color LightThemeAccent = Color.FromRgb(0x1E, 0x5A, 0xA8);

    /// <summary>
    /// Puts the colors for <paramref name="appTheme" /> into <paramref name="resources" />.
    /// </summary>
    public static void Apply(ResourceDictionary resources, AppTheme appTheme)
    {
        var dark = appTheme == AppTheme.Dark;
        resources[ReadOnlyCollectionForegroundKey] = Frozen(dark ? DarkThemeRed : Colors.Maroon);
        resources[WarningForegroundKey] = Frozen(dark ? DarkThemeRed : Colors.Red);
        resources[PanelBackgroundKey] = Frozen(dark ? DarkThemePanel : System.Windows.SystemColors.ControlLightColor);
        resources[PanelBorderKey] = Frozen(dark ? DarkThemePanelBorder : System.Windows.SystemColors.ControlLightColor);
        resources[ReadOnlyFieldBackgroundKey] = Frozen(dark ? DarkThemeReadOnlyField : LightThemeReadOnlyField);
        resources[ListBackgroundKey] = Frozen(dark ? DarkThemeList : Colors.White);
        resources[AccentForegroundKey] = Frozen(dark ? DarkThemeAccent : LightThemeAccent);
        resources[LinkForegroundKey] = Frozen(dark ? DarkThemeLink : System.Windows.SystemColors.HotTrackColor);
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
