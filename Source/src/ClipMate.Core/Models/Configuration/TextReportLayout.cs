namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// How text clips are laid out on the printed page (ClipMate 7's <c>RptPageText</c> reports).
/// </summary>
public enum TextReportLayout
{
    /// <summary>
    /// Portrait, clips one after another; a long clip runs on to the next page (ClipMate 7's <c>gbTextPM</c>, the default).
    /// </summary>
    PortraitMultiplePerPage,

    /// <summary>
    /// Landscape, clips one after another (<c>gbTextLM</c>).
    /// </summary>
    LandscapeMultiplePerPage,

    /// <summary>
    /// Portrait, each clip starts a new page (<c>gbTextP1</c>).
    /// </summary>
    PortraitOnePerPage,

    /// <summary>
    /// Landscape, each clip starts a new page (<c>gbTextL1</c>).
    /// </summary>
    LandscapeOnePerPage,
}
