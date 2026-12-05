using Tomlyn;
using Tomlyn.Serialization;

namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// Configuration settings for printing.
/// </summary>
public sealed class PrintConfiguration
{
    // Printer Selection
    /// <summary>
    /// Gets or sets the selected printer name. Null or empty string means use default printer.
    /// </summary>
    public string? SelectedPrinter { get; set; }

    // Header/Footer Options
    /// <summary>
    /// Gets or sets a value indicating whether to print the report header.
    /// </summary>
    public bool PrintHeader { get; set; } = true;

    /// <summary>
    /// Gets or sets the custom header text (e.g., "ClipMate Report (Text)").
    /// </summary>
    public string HeaderText { get; set; } = "ClipMate Report";

    /// <summary>
    /// Gets or sets a value indicating whether to print the page footer.
    /// </summary>
    public bool PrintFooter { get; set; } = true;

    /// <summary>
    /// Gets or sets the page footer, with fields that <see cref="Helpers.PrintFooterFields" /> fills in when printing: the page
    /// number, page count, and the date and time of printing (ClipMate 7's <c>RaveFooterText</c>, whose default this
    /// matches).
    /// </summary>
    public string FooterText { get; set; } = DefaultFooterText;

    /// <summary>
    /// Gets or sets a value indicating whether to include clip metadata in prints.
    /// </summary>
    public bool PrintDetails { get; set; } = true;

    // Print Behavior
    /// <summary>
    /// Gets or sets a value indicating whether QuickPrint is enabled (bypasses preview dialog).
    /// </summary>
    public bool QuickPrintEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether screen shots are printed as soon as they are captured: ClipMate's own
    /// screen captures and PrintScreen pictures (ClipMate 7's "Automatically print screen shots?").
    /// </summary>
    public bool PrintScreenshotsAutomatically { get; set; }

    // Reports
    /// <summary>
    /// Gets or sets the layout of text clips (ClipMate 7's <c>RptPageText</c>).
    /// </summary>
    public TextReportLayout TextReport { get; set; } = TextReportLayout.PortraitMultiplePerPage;

    /// <summary>
    /// Gets or sets the layout of pictures smaller than <see cref="LargePictureThreshold" /> on both sides (ClipMate 7's
    /// <c>RptPageBitmap</c>).
    /// </summary>
    public SmallPictureReportLayout SmallPictureReport { get; set; } = SmallPictureReportLayout.PortraitSixPerPage;

    /// <summary>
    /// Gets or sets the layout of pictures at least <see cref="LargePictureThreshold" /> pixels wide or high (ClipMate 7's
    /// <c>RptPageLargeBitmap</c>).
    /// </summary>
    public LargePictureReportLayout LargePictureReport { get; set; } = LargePictureReportLayout.LandscapeOnePerPage;

    /// <summary>
    /// Gets or sets the size, in pixels, from which a picture is large: a picture this wide or this high prints with
    /// <see cref="LargePictureReport" />. 0 makes every picture large, 9999 every picture small (ClipMate 7's
    /// <c>SinglePrintOverride</c>).
    /// </summary>
    public int LargePictureThreshold { get; set; } = 640;

    // Font
    /// <summary>
    /// Gets or sets the font that text clips print in (ClipMate 7's <c>PrintFontName</c>).
    /// </summary>
    public string FontName { get; set; } = "Courier New";

    /// <summary>
    /// Gets or sets the size, in points, that text clips print in (ClipMate 7's <c>PrintFontSize</c>).
    /// </summary>
    public int FontSize { get; set; } = 10;

    /// <summary>
    /// Gets or sets whether text clips print in bold (ClipMate 7's <c>PrintFontBold</c>).
    /// </summary>
    public bool FontBold { get; set; }

    /// <summary>
    /// The "one item per page" setting saved by versions before 5, read only so <see cref="ConfigurationUpgrader" /> can
    /// carry it over to <see cref="TextReport" />.
    /// </summary>
    [TomlInclude]
    [TomlPropertyName("single_item_per_page")]
    [TomlIgnore(Condition = TomlIgnoreCondition.WhenWriting)]
    internal bool? LegacySingleItemPerPage { get; set; }

    // Margins
    /// <summary>
    /// Gets or sets the margin unit (Inches or Millimeters).
    /// </summary>
    public MarginUnit MarginUnit { get; set; } = MarginUnit.Inches;

    /// <summary>
    /// Gets or sets the left margin.
    /// </summary>
    public double LeftMargin { get; set; } = 0.5;

    /// <summary>
    /// Gets or sets the right margin.
    /// </summary>
    public double RightMargin { get; set; } = 0.5;

    /// <summary>
    /// Gets or sets the top margin.
    /// </summary>
    public double TopMargin { get; set; } = 0.5;

    /// <summary>
    /// Gets or sets the bottom margin.
    /// </summary>
    public double BottomMargin { get; set; } = 0.5;

    /// <summary>
    /// The footer ClipMate prints unless you change it: the time and date of printing, then the page number and count.
    /// </summary>
    public const string DefaultFooterText = "Report Printed at {Time}  {Date}   {Page} of {Pages}";

    /// <summary>
    /// Returns a copy of these settings.
    /// </summary>
    public PrintConfiguration Clone() => (PrintConfiguration)MemberwiseClone();
}

/// <summary>
/// Margin unit enumeration.
/// </summary>
public enum MarginUnit
{
    /// <summary>
    /// Margins in inches.
    /// </summary>
    Inches,

    /// <summary>
    /// Margins in millimeters.
    /// </summary>
    Millimeters,
}
