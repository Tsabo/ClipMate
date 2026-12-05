using System.Drawing;
using ClipMate.Core.Models.Configuration;
using DevExpress.Drawing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;

namespace ClipMate.Platform.Services.Printing;

/// <summary>
/// What every ClipMate report has: the page's orientation and margins, and the header and footer from the Print options.
/// Sizes are in hundredths of an inch.
/// </summary>
public abstract class ClipReport : XtraReport
{
    private const float _detailsRowHeight = 18F;
    private const float _footerHeight = 30F;
    private const float _headerHeight = 40F;
    private const float _hundredthsPerInch = 100F;
    private const float _millimetersPerInch = 25.4F;
    private const string _detailsFontName = "Segoe UI";

    /// <summary>
    /// Sets up the page, header and footer.
    /// </summary>
    /// <param name="configuration">The Print options.</param>
    /// <param name="landscape">Whether the pages are landscape.</param>
    /// <param name="footerFormat">The footer as a page number format string (<c>{0}</c> page, <c>{1}</c> page count).</param>
    protected ClipReport(PrintConfiguration configuration, bool landscape, string footerFormat)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(footerFormat);

        ReportUnit = ReportUnit.HundredthsOfAnInch;
        Landscape = landscape;
        Margins = new DXMargins(
            ToHundredths(configuration.LeftMargin, configuration.MarginUnit),
            ToHundredths(configuration.RightMargin, configuration.MarginUnit),
            ToHundredths(configuration.TopMargin, configuration.MarginUnit),
            ToHundredths(configuration.BottomMargin, configuration.MarginUnit));

        var (pageWidth, pageHeight) = (PageWidthF, PageHeightF);
        if (landscape != pageWidth > pageHeight)
            (pageWidth, pageHeight) = (pageHeight, pageWidth);

        ContentWidth = pageWidth - Margins.Left - Margins.Right;
        ContentHeight = pageHeight - Margins.Top - Margins.Bottom;

        Bands.Add(new TopMarginBand { HeightF = Margins.Top });
        Bands.Add(new BottomMarginBand { HeightF = Margins.Bottom });

        if (configuration.PrintHeader)
        {
            Bands.Add(new PageHeaderBand { HeightF = _headerHeight, Controls = { HeaderLabel(configuration.HeaderText) } });
            ContentHeight -= _headerHeight;
        }

        if (configuration.PrintFooter)
        {
            Bands.Add(new PageFooterBand { HeightF = _footerHeight, Controls = { FooterInfo(footerFormat) } });
            ContentHeight -= _footerHeight;
        }
    }

    /// <summary>
    /// Gets the width a band's controls can use: the page between the left and right margins.
    /// </summary>
    protected float ContentWidth { get; }

    /// <summary>
    /// Gets the height a page has for clips: between the margins, less the header and footer.
    /// </summary>
    protected float ContentHeight { get; }

    /// <summary>
    /// Gets the height of the block <see cref="AddDetails" /> adds.
    /// </summary>
    protected static float DetailsHeight => 2 * _detailsRowHeight + 14F;

    /// <summary>
    /// Adds the clip's details at <paramref name="top" />: a rule, then its title and creator, then its source URL and
    /// when it was captured.
    /// </summary>
    protected static void AddDetails(Band band, float top, float width)
    {
        ArgumentNullException.ThrowIfNull(band);

        var valueWidth = Math.Max(width - 230F, 100F);
        var rightLeft = width - 190F;
        band.Controls.Add(new XRLabel
        {
            LocationF = new PointF(0F, top),
            SizeF = new SizeF(width, 2F),
            Borders = BorderSide.Bottom,
            BorderColor = Color.LightGray,
        });

        var row = top + 8F;
        band.Controls.Add(DetailsLabel("Title:", 0F, row, 40F, true));
        band.Controls.Add(DetailsValue("[Title]", 40F, row, valueWidth));
        band.Controls.Add(DetailsLabel("Creator:", rightLeft, row, 60F, true));
        band.Controls.Add(DetailsValue("[Creator]", rightLeft + 60F, row, 130F));

        row += _detailsRowHeight;
        band.Controls.Add(DetailsLabel("URL:", 0F, row, 40F, true));
        band.Controls.Add(DetailsValue("[Url]", 40F, row, valueWidth));
        band.Controls.Add(DetailsLabel("Date:", rightLeft, row, 60F, true));
        var date = DetailsValue("[Created]", rightLeft + 60F, row, 130F);
        date.TextFormatString = "{0:g}";
        band.Controls.Add(date);
    }

    /// <summary>
    /// Makes a one-line label for a clip's value, cut short with an ellipsis when it doesn't fit.
    /// </summary>
    protected static XRLabel DetailsValue(string expression, float left, float top, float width)
    {
        var label = DetailsLabel(string.Empty, left, top, width, false);
        label.WordWrap = false;
        label.TextTrimming = DXStringTrimming.EllipsisCharacter;
        label.ExpressionBindings.Add(new ExpressionBinding("BeforePrint", "Text", expression));

        return label;
    }

    private static XRLabel DetailsLabel(string text, float left, float top, float width, bool bold) => new()
    {
        Text = text,
        LocationF = new PointF(left, top),
        SizeF = new SizeF(width, _detailsRowHeight),
        Font = new DXFont(_detailsFontName, 9F, bold ? DXFontStyle.Bold : DXFontStyle.Regular),
        Padding = new PaddingInfo(2, 2, 0, 0, 100F),
        TextAlignment = bold ? TextAlignment.MiddleRight : TextAlignment.MiddleLeft,
    };

    private XRLabel HeaderLabel(string text) => new()
    {
        Text = text,
        LocationF = new PointF(0F, 5F),
        SizeF = new SizeF(ContentWidth, 25F),
        Font = new DXFont(_detailsFontName, 14F, DXFontStyle.Bold),
        Padding = new PaddingInfo(2, 2, 0, 0, 100F),
        TextAlignment = TextAlignment.MiddleLeft,
    };

    private XRPageInfo FooterInfo(string format) => new()
    {
        PageInfo = PageInfo.NumberOfTotal,
        TextFormatString = format,
        LocationF = new PointF(0F, 5F),
        SizeF = new SizeF(ContentWidth, 20F),
        Font = new DXFont(_detailsFontName, 8F),
        Padding = new PaddingInfo(2, 2, 0, 0, 100F),
        TextAlignment = TextAlignment.TopCenter,
    };

    private static float ToHundredths(double margin, MarginUnit unit) =>
        (float)(unit == MarginUnit.Millimeters ? margin / _millimetersPerInch : margin) * _hundredthsPerInch;
}
