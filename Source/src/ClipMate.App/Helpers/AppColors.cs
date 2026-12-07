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

    // A soft red that reads well on a dark background: Visual Studio Code's error text color in its dark theme.
    private static readonly Color DarkThemeRed = Color.FromRgb(0xF4, 0x87, 0x71);

    /// <summary>
    /// Puts the colors for <paramref name="appTheme" /> into <paramref name="resources" />.
    /// </summary>
    public static void Apply(ResourceDictionary resources, AppTheme appTheme)
    {
        var dark = appTheme == AppTheme.Dark;
        resources[ReadOnlyCollectionForegroundKey] = Frozen(dark ? DarkThemeRed : Colors.Maroon);
        resources[WarningForegroundKey] = Frozen(dark ? DarkThemeRed : Colors.Red);
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
