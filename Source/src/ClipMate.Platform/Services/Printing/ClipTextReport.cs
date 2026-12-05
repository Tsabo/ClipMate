using System.Drawing;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using DevExpress.Drawing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;

namespace ClipMate.Platform.Services.Printing;

/// <summary>
/// Text clips one after another, in the print font, a long clip running on to the next page; or one clip to a page.
/// </summary>
public sealed class ClipTextReport : ClipReport
{
    private const float _spaceAfterClip = 20F;

    /// <summary>
    /// Lays out <paramref name="clips" /> with the Print options' text report.
    /// </summary>
    public ClipTextReport(IReadOnlyList<PrintClipData> clips, PrintConfiguration configuration, string footerFormat)
        : base(configuration, IsLandscape(configuration.TextReport), footerFormat)
    {
        ArgumentNullException.ThrowIfNull(clips);

        DataSource = clips;

        var detail = new DetailBand();
        var top = 0F;
        if (configuration.PrintDetails)
        {
            AddDetails(detail, top, ContentWidth);
            top += DetailsHeight;
        }

        var content = new XRLabel
        {
            LocationF = new PointF(0F, top),
            SizeF = new SizeF(ContentWidth, 20F),
            Multiline = true,
            WordWrap = true,
            CanGrow = true,
            Font = new DXFont(configuration.FontName, configuration.FontSize, configuration.FontBold ? DXFontStyle.Bold : DXFontStyle.Regular),
            Padding = new PaddingInfo(0, 0, 0, 0, 100F),
        };
        content.ExpressionBindings.Add(new ExpressionBinding("BeforePrint", "Text", "[Content]"));
        detail.Controls.Add(content);

        detail.HeightF = top + content.HeightF + _spaceAfterClip;
        if (configuration.TextReport is TextReportLayout.PortraitOnePerPage or TextReportLayout.LandscapeOnePerPage)
            detail.PageBreak = PageBreak.AfterBandExceptLastEntry;

        Bands.Add(detail);
    }

    private static bool IsLandscape(TextReportLayout layout) =>
        layout is TextReportLayout.LandscapeMultiplePerPage or TextReportLayout.LandscapeOnePerPage;
}
