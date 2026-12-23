namespace ClipMate.Core.Events;

/// <summary>
/// Asks every text editor to save the edits it hasn't saved yet, before something changes or locks their clips, or ClipMate
/// exits. Editors otherwise save a moment after the last change.
/// </summary>
public sealed class SaveClipEditsRequest
{
    private readonly List<Task> _saves = [];

    /// <summary>
    /// Completes once every editor that answered has saved.
    /// </summary>
    public Task Completion => Task.WhenAll(_saves);

    /// <summary>
    /// Answers the request.
    /// </summary>
    public void Add(Task save) => _saves.Add(save);
}
