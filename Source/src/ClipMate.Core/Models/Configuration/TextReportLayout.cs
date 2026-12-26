namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// How text clips are laid out on the printed page, as in ClipMate 7.
/// </summary>
public enum TextReportLayout
{
    /// <summary>
    /// Portrait, clips one after another; a long clip runs on to the next page (the default, as in ClipMate 7).
    /// </summary>
    PortraitMultiplePerPage,

    /// <summary>
    /// Landscape, clips one after another.
    /// </summary>
    LandscapeMultiplePerPage,

    /// <summary>
    /// Portrait, each clip starts a new page.
    /// </summary>
    PortraitOnePerPage,

    /// <summary>
    /// Landscape, each clip starts a new page.
    /// </summary>
    LandscapeOnePerPage,
}
