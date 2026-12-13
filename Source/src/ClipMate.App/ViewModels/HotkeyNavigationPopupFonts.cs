using ClipMate.App.Helpers;
using ClipMate.Core.Models.Configuration;
using FontFamily = System.Windows.Media.FontFamily;

namespace ClipMate.App.ViewModels;

/// <summary>
/// The fonts of the hotkey navigation popup, from the Fonts options tab: the title and collection in the controls font,
/// the preview in the ClipList font. The popup's notification window is not one AppFonts reaches, so they are bound.
/// </summary>
public sealed record HotkeyNavigationPopupFonts
{
    /// <summary>
    /// The collection line's size relative to the title, as the popup has always drawn it (11 against 12).
    /// </summary>
    public const double CollectionScale = 11.0 / 12.0;

    private const double _defaultPreviewFontSize = 11;

    /// <summary>
    /// Gets the fonts with nothing chosen on the Fonts options tab: the system font, and Consolas for the preview.
    /// </summary>
    public static HotkeyNavigationPopupFonts Default { get; } = new()
    {
        TitleFontFamily = System.Windows.SystemFonts.MessageFontFamily,
        TitleFontSize = System.Windows.SystemFonts.MessageFontSize,
        PreviewFontFamily = new FontFamily("Consolas"),
        PreviewFontSize = _defaultPreviewFontSize,
    };

    /// <summary>
    /// Gets the font of the title and the collection.
    /// </summary>
    public required FontFamily TitleFontFamily { get; init; }

    /// <summary>
    /// Gets the title's size in device-independent units.
    /// </summary>
    public required double TitleFontSize { get; init; }

    /// <summary>
    /// Gets the collection line's size in device-independent units: a little smaller than the title.
    /// </summary>
    public double CollectionFontSize => TitleFontSize * CollectionScale;

    /// <summary>
    /// Gets the font of the clip's first lines.
    /// </summary>
    public required FontFamily PreviewFontFamily { get; init; }

    /// <summary>
    /// Gets the preview's size in device-independent units.
    /// </summary>
    public required double PreviewFontSize { get; init; }

    /// <summary>
    /// The fonts chosen in <paramref name="appearance" />. As in the main window, an empty ClipList font means the
    /// controls font, and a font left empty keeps the popup's own.
    /// </summary>
    public static HotkeyNavigationPopupFonts From(AppearanceConfiguration appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);

        var fonts = Default;
        if (!string.IsNullOrWhiteSpace(appearance.ControlsFontFamily))
        {
            var family = new FontFamily(appearance.ControlsFontFamily);
            var size = SizeOrDefault(appearance.ControlsFontSize, Default.TitleFontSize);
            fonts = fonts with
            {
                TitleFontFamily = family,
                TitleFontSize = size,
                PreviewFontFamily = family,
                PreviewFontSize = size,
            };
        }

        if (!string.IsNullOrWhiteSpace(appearance.ClipListFontFamily))
        {
            fonts = fonts with
            {
                PreviewFontFamily = new FontFamily(appearance.ClipListFontFamily),
                PreviewFontSize = SizeOrDefault(appearance.ClipListFontSize, _defaultPreviewFontSize),
            };
        }

        return fonts;
    }

    private static double SizeOrDefault(double points, double defaultUnits) =>
        points > 0 ? AppFonts.PointsToUnits(points) : defaultUnits;
}
