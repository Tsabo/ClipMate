using ClipMate.App.ViewModels;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;

namespace ClipMate.App.Views.Dialogs;

public partial class PrintPreviewDialog
{
    private readonly PrintPreviewViewModel _printPreviewViewModel;

    public PrintPreviewDialog(PrintPreviewViewModel printPreviewViewModel)
    {
        _printPreviewViewModel = printPreviewViewModel ?? throw new ArgumentNullException(nameof(printPreviewViewModel));
        DataContext = _printPreviewViewModel;
        InitializeComponent();
    }

    /// <summary>
    /// Sets the clips to print and configuration.
    /// </summary>
    public async Task SetClips(List<Guid> clipIds, string databaseKey, PrintConfiguration config)
        => await _printPreviewViewModel.SetClips(clipIds, databaseKey, config);

    /// <summary>
    /// Sets one HTML clip to print, as the HTML view shows it.
    /// </summary>
    public async Task SetHtml(PrintClipData clip, PrintConfiguration config)
        => await _printPreviewViewModel.SetHtml(clip, config);
}
