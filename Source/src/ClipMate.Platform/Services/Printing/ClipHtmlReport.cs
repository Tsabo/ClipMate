using System.Drawing;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using DevExpress.XtraReports.UI;

namespace ClipMate.Platform.Services.Printing;

/// <summary>
/// One HTML clip as the HTML view shows it, formatted, running on over as many pages as it needs, in the text report's
/// orientation.
/// </summary>
public sealed class ClipHtmlReport : ClipReport
{
    /// <summary>
    /// Lays out <paramref name="clip" />, whose <see cref="PrintClipData.Content" /> is its HTML.
    /// </summary>
    public ClipHtmlReport(PrintClipData clip, PrintConfiguration configuration, string footerFormat)
        : base(configuration, configuration.TextReport is TextReportLayout.LandscapeMultiplePerPage or TextReportLayout.LandscapeOnePerPage, footerFormat)
    {
        ArgumentNullException.ThrowIfNull(clip);

        DataSource = new[] { clip };

        var detail = new DetailBand();
        var top = 0F;
        if (configuration.PrintDetails)
        {
            AddDetails(detail, top, ContentWidth);
            top += DetailsHeight;
        }

        var content = new XRRichText
        {
            LocationF = new PointF(0F, top),
            SizeF = new SizeF(ContentWidth, 20F),
            CanGrow = true,
            Html = clip.Content ?? string.Empty,
        };
        detail.Controls.Add(content);
        detail.HeightF = top + content.HeightF;

        Bands.Add(detail);
    }
}
