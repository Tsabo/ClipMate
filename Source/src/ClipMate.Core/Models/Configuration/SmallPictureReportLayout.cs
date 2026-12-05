namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// How pictures under <see cref="PrintConfiguration.LargePictureThreshold" /> are laid out on the printed page
/// (ClipMate 7's <c>RptPageBitmap</c> reports).
/// </summary>
public enum SmallPictureReportLayout
{
    /// <summary>
    /// Portrait, six pictures to a page in three rows of two (ClipMate 7's <c>gbImageP6</c>, the default).
    /// </summary>
    PortraitSixPerPage,

    /// <summary>
    /// Landscape, four pictures to a page in two rows of two (<c>gbImageL4</c>).
    /// </summary>
    LandscapeFourPerPage,
}
