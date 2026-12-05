using System.Globalization;
using ClipMate.Core.Helpers;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using DevExpress.XtraReports.UI;

namespace ClipMate.Platform.Services.Printing;

/// <summary>
/// Makes the printed document for a set of clips, as ClipMate 7 does: text clips in the text report, then large
/// pictures, then small ones, each report on its own pages with its own orientation, numbered as one document.
/// </summary>
public static class ClipReportBuilder
{
    /// <summary>
    /// Lays out and renders <paramref name="clips" /> with the Print options; null when there is nothing to print.
    /// </summary>
    /// <param name="clips">The clips, in the order they were selected.</param>
    /// <param name="configuration">The Print options.</param>
    /// <param name="printedAt">When they are printed, for the footer.</param>
    /// <param name="culture">The culture the footer's date and time are written in.</param>
    public static async Task<XtraReport?> BuildAsync(IReadOnlyList<PrintClipData> clips, PrintConfiguration configuration,
        DateTime printedAt, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(clips);
        ArgumentNullException.ThrowIfNull(configuration);

        var footerFormat = PrintFooterFields.ToPageNumberFormat(configuration.FooterText, printedAt, culture);
        var sorted = PrintClipSorter.Sort(clips, configuration.LargePictureThreshold, PrintClipSorter.Measure);

        var reports = new List<XtraReport>(3);
        if (sorted.Text.Count > 0)
            reports.Add(new ClipTextReport(sorted.Text, configuration, footerFormat));

        if (sorted.LargePictures.Count > 0)
            reports.Add(ClipPictureReport.ForLargePictures(sorted.LargePictures, configuration, footerFormat));

        if (sorted.SmallPictures.Count > 0)
            reports.Add(ClipPictureReport.ForSmallPictures(sorted.SmallPictures, configuration, footerFormat));

        if (reports.Count == 0)
            return null;

        foreach (var report in reports)
            await report.CreateDocumentAsync();

        var document = reports[0];
        foreach (var report in reports.Skip(1))
            document.ModifyDocument(pages => pages.AddPages(report.Pages));

        document.PrintingSystem.ContinuousPageNumbering = true;

        return document;
    }

    /// <summary>
    /// Lays out and renders one HTML clip, formatted as the HTML view shows it, with the Print options.
    /// </summary>
    /// <param name="clip">The clip, with its HTML as <see cref="PrintClipData.Content" />.</param>
    /// <param name="configuration">The Print options.</param>
    /// <param name="printedAt">When it is printed, for the footer.</param>
    /// <param name="culture">The culture the footer's date and time are written in.</param>
    public static async Task<XtraReport> BuildHtmlAsync(PrintClipData clip, PrintConfiguration configuration, DateTime printedAt,
        CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var footerFormat = PrintFooterFields.ToPageNumberFormat(configuration.FooterText, printedAt, culture);
        var report = new ClipHtmlReport(clip, configuration, footerFormat);
        await report.CreateDocumentAsync();

        return report;
    }
}
