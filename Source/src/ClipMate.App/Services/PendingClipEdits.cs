using ClipMate.App.Models;

namespace ClipMate.App.Services;

/// <summary>
/// The edits of one text editor that aren't saved yet. They are saved one at a time, in the order they were made, each to the
/// clip it was made in. Used on the UI thread.
/// </summary>
public sealed class PendingClipEdits
{
    private readonly List<ClipEdit> _edits = [];
    private readonly Func<ClipEdit, bool, Task> _save;
    private readonly SemaphoreSlim _saving = new(1, 1);

    /// <param name="save">Saves an edit; the second argument is whether its clip should be put on the clipboard.</param>
    public PendingClipEdits(Func<ClipEdit, bool, Task> save)
    {
        _save = save ?? throw new ArgumentNullException(nameof(save));
    }

    /// <summary>
    /// The latest edit of the text that isn't saved yet, or null.
    /// </summary>
    public ClipEdit? LatestTextEdit => _edits.FindLast(p => p.Text != null);

    /// <summary>
    /// Adds an edit, which replaces what it changes in an earlier edit of the same clip.
    /// </summary>
    public void Add(ClipEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        var index = _edits.FindIndex(p => p.DatabaseKey == edit.DatabaseKey && p.ClipDataId == edit.ClipDataId);
        if (index < 0)
        {
            _edits.Add(edit);
            return;
        }

        _edits[index] = _edits[index] with
        {
            Text = edit.Text ?? _edits[index].Text,
            Language = edit.Language ?? _edits[index].Language,
        };
    }

    /// <summary>
    /// Forgets the edits of a clip that aren't saved yet.
    /// </summary>
    public void Discard(Guid clipId) => _edits.RemoveAll(p => p.ClipId == clipId);

    /// <summary>
    /// Saves every edit, including any made while saving. Completes once no save is running.
    /// </summary>
    /// <param name="putOnClipboard">Whether the edited clip should be put on the clipboard.</param>
    public async Task SaveAsync(bool putOnClipboard)
    {
        await _saving.WaitAsync();
        try
        {
            while (_edits.Count > 0)
            {
                var edit = _edits[0];
                _edits.RemoveAt(0);
                await _save(edit, putOnClipboard);
            }
        }
        finally
        {
            _saving.Release();
        }
    }
}
