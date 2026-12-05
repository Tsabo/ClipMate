namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// How pictures at or over <see cref="PrintConfiguration.LargePictureThreshold" /> are laid out on the printed page,
/// one to a page (ClipMate 7's <c>RptPageLargeBitmap</c> reports).
/// </summary>
public enum LargePictureReportLayout
{
    /// <summary>
    /// Landscape, one picture to a page (ClipMate 7's <c>gbImageL1</c>, the default).
    /// </summary>
    LandscapeOnePerPage,

    /// <summary>
    /// Portrait, one picture to a page (<c>gbImageP1</c>).
    /// </summary>
    PortraitOnePerPage,
}
