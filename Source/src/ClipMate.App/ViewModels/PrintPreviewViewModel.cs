using System.Globalization;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Platform.Services.Printing;
using CommunityToolkit.Mvvm.ComponentModel;
using DevExpress.XtraReports.UI;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.ViewModels;

public partial class PrintPreviewViewModel : ObservableObject
{
    private readonly ILogger _logger;
    private readonly IPrintService _printService;

    [ObservableProperty]
    private XtraReport? _report;

    public PrintPreviewViewModel(IPrintService printService, ILogger<PrintPreviewViewModel> logger)
    {
        _printService = printService;
        _logger = logger;
    }

    /// <summary>
    /// Loads the clips and renders them into <see cref="Report" />, which stays null when nothing could be printed.
    /// </summary>
    public async Task SetClips(List<Guid> clipIds, string databaseKey, PrintConfiguration config)
    {
        try
        {
            var clipData = await _printService.LoadClipDataForPrintingAsync(clipIds, databaseKey);
            Report = await ClipReportBuilder.BuildAsync(clipData, config, DateTime.Now, CultureInfo.CurrentCulture);

            _logger.LogInformation("Print preview loaded successfully with {Count} clips", clipData.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load print preview");
        }
    }

    /// <summary>
    /// Renders one HTML clip, as the HTML view shows it, into <see cref="Report" />.
    /// </summary>
    /// <param name="clip">The clip, with the HTML as its <see cref="PrintClipData.Content" />.</param>
    /// <param name="config">The Print options.</param>
    public async Task SetHtml(PrintClipData clip, PrintConfiguration config)
    {
        try
        {
            Report = await ClipReportBuilder.BuildHtmlAsync(clip, config, DateTime.Now, CultureInfo.CurrentCulture);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load the HTML print preview");
        }
    }
}
