using System.Windows;
using System.Windows.Controls;
using ClipMate.Core.Events;
using DevExpress.Xpf.Grid;
using Microsoft.Extensions.Logging;
using ClipModel = ClipMate.Core.Models.Clip;
using ToolTip = System.Windows.Controls.ToolTip;

namespace ClipMate.App.Controls;

/// <summary>
/// The tooltip over a clip's title: its title, then the start of its text once that is read.
/// </summary>
public partial class ClipListControl
{
    private CancellationTokenSource? _hintLoad;
    private ToolTip? _shownHint;
    private Guid? _shownHintClipId;

    private async void ClipHint_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is not ToolTip { Content: TextBlock text } hint ||
            ((hint.DataContext as GridCellData)?.RowData ?? (hint.DataContext as CardHeaderData)?.RowData)?.Row is not ClipModel clip)
            return;

        CancelHintLoad();
        using var load = new CancellationTokenSource();
        _hintLoad = load;
        _shownHint = hint;
        _shownHintClipId = clip.Id;
        text.Text = clip.DisplayTitle;
        try
        {
            var reader = _clipHintReader;
            var databaseKey = GetClipListViewModel()?.CurrentDatabaseKey;
            if (reader == null || await Task.Run(() => reader.ReadAsync(clip, databaseKey, load.Token), load.Token) is not { } start)
                return;

            // Closed, on another clip, or locked while its text was read
            if (_hintLoad != load || load.IsCancellationRequested || clip is { Encrypted: true, IsDecrypted: false })
                return;

            text.Text = clip.CustomTitle
                ? $"{clip.DisplayTitle}\n\n{start}"
                : start;
        }
        catch (OperationCanceledException)
        {
            // The mouse left the clip
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to show the tooltip of clip {ClipId}", clip.Id);
        }
        finally
        {
            if (_hintLoad == load)
                _hintLoad = null;
        }
    }

    private void ClipHint_Closed(object sender, RoutedEventArgs e)
    {
        if (sender is ToolTip { Content: TextBlock text })
            text.Text = string.Empty;

        if (sender != _shownHint)
            return;

        CancelHintLoad();
        _shownHint = null;
        _shownHintClipId = null;
    }

    /// <summary>
    /// Takes the text of a clip that was locked off the screen, even while the mouse stays on it.
    /// </summary>
    private void OnClipLocked(object recipient, ClipCacheExpiredMessage message) => Dispatcher.InvokeAsync(() =>
    {
        if (_shownHintClipId != message.ClipId || _shownHint == null)
            return;

        CancelHintLoad();
        _shownHint.IsOpen = false;
    });

    private void CancelHintLoad()
    {
        _hintLoad?.Cancel();
        _hintLoad = null;
    }
}
