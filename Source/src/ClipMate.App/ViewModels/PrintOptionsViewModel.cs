using System.Collections.ObjectModel;
using System.Drawing.Printing;
using System.Drawing.Text;
using ClipMate.App.Models;
using ClipMate.Core.Helpers;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for the Print Options.
/// </summary>
public sealed partial class PrintOptionsViewModel : ObservableObject
{
    private const string _defaultPrinter = "(Default Printer)";
    private readonly IConfigurationService _configurationService;

    [ObservableProperty]
    private double _bottomMargin;

    [ObservableProperty]
    private bool _fontBold;

    [ObservableProperty]
    private string _fontName = string.Empty;

    [ObservableProperty]
    private int _fontSize;

    [ObservableProperty]
    private string _footerText = string.Empty;

    [ObservableProperty]
    private string _headerText = string.Empty;

    [ObservableProperty]
    private LargePictureReportLayout _largePictureReport;

    [ObservableProperty]
    private int _largePictureThreshold;

    [ObservableProperty]
    private double _leftMargin;

    [ObservableProperty]
    private bool _marginsInInches;

    [ObservableProperty]
    private bool _marginsInMillimeters;

    [ObservableProperty]
    private bool _printDetails;

    [ObservableProperty]
    private bool _printFooter;

    [ObservableProperty]
    private bool _printHeader;

    [ObservableProperty]
    private bool _printScreenshotsAutomatically;

    [ObservableProperty]
    private bool _quickPrintEnabled;

    [ObservableProperty]
    private double _rightMargin;

    [ObservableProperty]
    private string? _selectedPrinter;

    [ObservableProperty]
    private SmallPictureReportLayout _smallPictureReport;

    [ObservableProperty]
    private TextReportLayout _textReport;

    [ObservableProperty]
    private double _topMargin;

    public PrintOptionsViewModel(IConfigurationService configurationService)
    {
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        LoadAvailablePrinters();
        LoadAvailableFonts();
        MarginsInInches = true;
    }

    public ObservableCollection<string> AvailablePrinters { get; } = [];

    /// <summary>
    /// Gets the fonts installed on this PC, for the print font.
    /// </summary>
    public ObservableCollection<string> AvailableFonts { get; } = [];

    /// <summary>
    /// Gets the layouts for text clips.
    /// </summary>
    public IReadOnlyList<ChoiceOption<TextReportLayout>> TextReportOptions { get; } =
    [
        new(TextReportLayout.PortraitMultiplePerPage, "Portrait, several clips to a page"),
        new(TextReportLayout.LandscapeMultiplePerPage, "Landscape, several clips to a page"),
        new(TextReportLayout.PortraitOnePerPage, "Portrait, one clip to a page"),
        new(TextReportLayout.LandscapeOnePerPage, "Landscape, one clip to a page"),
    ];

    /// <summary>
    /// Gets the layouts for pictures under the large picture threshold.
    /// </summary>
    public IReadOnlyList<ChoiceOption<SmallPictureReportLayout>> SmallPictureReportOptions { get; } =
    [
        new(SmallPictureReportLayout.PortraitSixPerPage, "Portrait, 6 to a page"),
        new(SmallPictureReportLayout.LandscapeFourPerPage, "Landscape, 4 to a page"),
    ];

    /// <summary>
    /// Gets the layouts for pictures at or over the large picture threshold.
    /// </summary>
    public IReadOnlyList<ChoiceOption<LargePictureReportLayout>> LargePictureReportOptions { get; } =
    [
        new(LargePictureReportLayout.LandscapeOnePerPage, "Landscape, 1 to a page"),
        new(LargePictureReportLayout.PortraitOnePerPage, "Portrait, 1 to a page"),
    ];

    /// <summary>
    /// Gets the footer fields, for the footer's Insert menu.
    /// </summary>
    public IReadOnlyList<ChoiceOption<string>> FooterFields { get; } =
    [
        new(PrintFooterFields.Page, "Page number"),
        new(PrintFooterFields.Pages, "Page count"),
        new(PrintFooterFields.Date, "Date printed"),
        new(PrintFooterFields.Time, "Time printed"),
    ];

    public void LoadAsync() => LoadConfiguration(_configurationService.Configuration.Print);

    public void SaveAsync() => _configurationService.Configuration.Print = SaveConfiguration(_configurationService.Configuration.Print);

    /// <summary>
    /// Adds a field to the end of the footer.
    /// </summary>
    [RelayCommand]
    private void InsertFooterField(string? field)
    {
        if (string.IsNullOrEmpty(field))
            return;

        FooterText = FooterText.Length == 0 || FooterText.EndsWith(' ') ? FooterText + field : $"{FooterText} {field}";
    }

    /// <summary>
    /// Puts the default footer back.
    /// </summary>
    [RelayCommand]
    private void ResetFooterText() => FooterText = PrintConfiguration.DefaultFooterText;

    private void LoadConfiguration(PrintConfiguration config)
    {
        SelectedPrinter = string.IsNullOrEmpty(config.SelectedPrinter) ? _defaultPrinter : config.SelectedPrinter;
        PrintHeader = config.PrintHeader;
        HeaderText = config.HeaderText;
        PrintFooter = config.PrintFooter;
        FooterText = config.FooterText;
        PrintDetails = config.PrintDetails;
        QuickPrintEnabled = config.QuickPrintEnabled;
        PrintScreenshotsAutomatically = config.PrintScreenshotsAutomatically;
        TextReport = config.TextReport;
        SmallPictureReport = config.SmallPictureReport;
        LargePictureReport = config.LargePictureReport;
        LargePictureThreshold = config.LargePictureThreshold;
        FontName = config.FontName;
        FontSize = config.FontSize;
        FontBold = config.FontBold;
        MarginsInInches = config.MarginUnit == MarginUnit.Inches;
        MarginsInMillimeters = config.MarginUnit == MarginUnit.Millimeters;
        LeftMargin = config.LeftMargin;
        RightMargin = config.RightMargin;
        TopMargin = config.TopMargin;
        BottomMargin = config.BottomMargin;
    }

    private PrintConfiguration SaveConfiguration(PrintConfiguration current)
    {
        var config = current.Clone();
        config.SelectedPrinter = SelectedPrinter;
        config.PrintHeader = PrintHeader;
        config.HeaderText = HeaderText;
        config.PrintFooter = PrintFooter;
        config.FooterText = FooterText;
        config.PrintDetails = PrintDetails;
        config.QuickPrintEnabled = QuickPrintEnabled;
        config.PrintScreenshotsAutomatically = PrintScreenshotsAutomatically;
        config.TextReport = TextReport;
        config.SmallPictureReport = SmallPictureReport;
        config.LargePictureReport = LargePictureReport;
        config.LargePictureThreshold = LargePictureThreshold;
        config.FontName = FontName;
        config.FontSize = FontSize;
        config.FontBold = FontBold;
        config.MarginUnit = MarginsInInches
            ? MarginUnit.Inches
            : MarginUnit.Millimeters;

        config.LeftMargin = LeftMargin;
        config.RightMargin = RightMargin;
        config.TopMargin = TopMargin;
        config.BottomMargin = BottomMargin;

        return config;
    }

    private void LoadAvailablePrinters()
    {
        try
        {
            AvailablePrinters.Add(_defaultPrinter);
            var printers = PrinterSettings.InstalledPrinters;
            foreach (string printer in printers)
                AvailablePrinters.Add(printer);

            if (string.IsNullOrEmpty(SelectedPrinter))
                SelectedPrinter = AvailablePrinters.FirstOrDefault();
        }
        catch
        {
            AvailablePrinters.Add(_defaultPrinter);
            SelectedPrinter = _defaultPrinter;
        }
    }

    private void LoadAvailableFonts()
    {
        using var fonts = new InstalledFontCollection();
        foreach (var family in fonts.Families.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
            AvailableFonts.Add(family.Name);
    }

    partial void OnMarginsInInchesChanged(bool value)
    {
        if (value)
            MarginsInMillimeters = false;
    }

    partial void OnMarginsInMillimetersChanged(bool value)
    {
        if (value)
            MarginsInInches = false;
    }
}
