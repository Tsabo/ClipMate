namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// How pictures at or over <see cref="PrintConfiguration.LargePictureThreshold" /> are laid out on the printed page,
/// one to a page, as in ClipMate 7.
/// </summary>
public enum LargePictureReportLayout
{
    /// <summary>
    /// Landscape, one picture to a page (the default, as in ClipMate 7).
    /// </summary>
    LandscapeOnePerPage,

    /// <summary>
    /// Portrait, one picture to a page.
    /// </summary>
    PortraitOnePerPage,
}
