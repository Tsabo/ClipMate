namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// How pictures under <see cref="PrintConfiguration.LargePictureThreshold" /> are laid out on the printed page,
/// as in ClipMate 7.
/// </summary>
public enum SmallPictureReportLayout
{
    /// <summary>
    /// Portrait, six pictures to a page in three rows of two (the default, as in ClipMate 7).
    /// </summary>
    PortraitSixPerPage,

    /// <summary>
    /// Landscape, four pictures to a page in two rows of two.
    /// </summary>
    LandscapeFourPerPage,
}
