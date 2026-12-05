using System.Drawing;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;

namespace ClipMate.Platform.Services.Printing;

/// <summary>
/// Pictures in a grid of cells, one page at a time: one to a page for large pictures, six or four for small ones. A
/// picture bigger than its cell is shrunk to fit, keeping its shape; a smaller one prints at its own size.
/// </summary>
public sealed class ClipPictureReport : ClipReport
{
    private const float _captionHeight = 18F;
    private const float _cellGap = 10F;

    private ClipPictureReport(IReadOnlyList<PrintClipData> clips, PrintConfiguration configuration, string footerFormat,
        bool landscape, int columns, int rows)
        : base(configuration, landscape, footerFormat)
    {
        ArgumentNullException.ThrowIfNull(clips);

        DataSource = clips;

        // Rounded down so a page's last row never spills over to the next page
        var cellWidth = MathF.Floor(ContentWidth / columns);
        var cellHeight = MathF.Floor(ContentHeight / rows) - 1F;
        var detail = new DetailBand { HeightF = cellHeight, KeepTogether = true };

        if (columns > 1)
        {
            detail.MultiColumn.Mode = MultiColumnMode.UseColumnCount;
            detail.MultiColumn.ColumnCount = columns;
            detail.MultiColumn.ColumnSpacing = 0F;
            detail.MultiColumn.Layout = ColumnLayout.AcrossThenDown;
        }

        var top = 0F;
        if (configuration.PrintDetails && columns == 1 && rows == 1)
        {
            AddDetails(detail, top, cellWidth);
            top += DetailsHeight;
        }
        else if (configuration.PrintDetails)
        {
            detail.Controls.Add(DetailsValue("[Title]", 0F, top, cellWidth - _cellGap));
            detail.Controls.Add(Caption("[Created]", top + _captionHeight, cellWidth - _cellGap));
            top += 2 * _captionHeight;
        }

        var picture = new XRPictureBox
        {
            LocationF = new PointF(0F, top),
            SizeF = new SizeF(cellWidth - _cellGap, cellHeight - top - _cellGap),
            Sizing = ImageSizeMode.Squeeze,
            ImageAlignment = columns == 1 && rows == 1 ? ImageAlignment.MiddleCenter : ImageAlignment.TopCenter,
            UseImageMetadata = true,
        };
        picture.ExpressionBindings.Add(new ExpressionBinding("BeforePrint", "ImageSource", "[ImageData]"));
        detail.Controls.Add(picture);

        if (columns == 1 && rows == 1)
            detail.PageBreak = PageBreak.AfterBandExceptLastEntry;

        Bands.Add(detail);
    }

    /// <summary>
    /// Lays out large pictures, one to a page, with the Print options' large picture report.
    /// </summary>
    public static ClipPictureReport ForLargePictures(IReadOnlyList<PrintClipData> clips, PrintConfiguration configuration, string footerFormat)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return new ClipPictureReport(clips, configuration, footerFormat,
            configuration.LargePictureReport == LargePictureReportLayout.LandscapeOnePerPage, 1, 1);
    }

    /// <summary>
    /// Lays out small pictures, several to a page, with the Print options' small picture report.
    /// </summary>
    public static ClipPictureReport ForSmallPictures(IReadOnlyList<PrintClipData> clips, PrintConfiguration configuration, string footerFormat)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return configuration.SmallPictureReport == SmallPictureReportLayout.LandscapeFourPerPage
            ? new ClipPictureReport(clips, configuration, footerFormat, true, 2, 2)
            : new ClipPictureReport(clips, configuration, footerFormat, false, 2, 3);
    }

    private static XRLabel Caption(string expression, float top, float width)
    {
        var label = DetailsValue(expression, 0F, top, width);
        label.TextFormatString = "{0:g}";

        return label;
    }
}
