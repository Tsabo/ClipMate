using ClipMate.App.ViewModels;
using ClipMate.Core.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ClipMate.App.Services;

/// <summary>
/// <see cref="IClipPrinter" /> using the same report as the print preview.
/// </summary>
public sealed class ClipPrinter : IClipPrinter
{
    private const string _defaultPrinter = "(Default Printer)";
    private readonly IConfigurationService _configurationService;
    private readonly IServiceProvider _serviceProvider;

    public ClipPrinter(IServiceProvider serviceProvider, IConfigurationService configurationService)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
    }

    /// <inheritdoc />
    public async Task PrintAsync(IReadOnlyList<Guid> clipIds, string databaseKey)
    {
        var printConfig = _configurationService.Configuration.Print;
        var viewModel = _serviceProvider.GetRequiredService<PrintPreviewViewModel>();
        await viewModel.SetClips(clipIds.ToList(), databaseKey, printConfig);

        if (viewModel.Report == null)
            throw new InvalidOperationException("Report generation failed.");

        if (!string.IsNullOrEmpty(printConfig.SelectedPrinter) && printConfig.SelectedPrinter != _defaultPrinter)
            viewModel.Report.PrinterName = printConfig.SelectedPrinter;

        await viewModel.Report.PrintAsync();
    }
}
