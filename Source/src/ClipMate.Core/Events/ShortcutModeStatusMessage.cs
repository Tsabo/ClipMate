namespace ClipMate.Core.Events;

/// <summary>
/// Message sent when the status of shortcut mode or QuickPick changes.
/// Used to update the status bar with what is being filtered.
/// </summary>
public sealed class ShortcutModeStatusMessage
{
    public ShortcutModeStatusMessage(bool isActive, string filter, int matchCount, int charactersNeeded = 0)
    {
        IsActive = isActive;
        Filter = filter;
        MatchCount = matchCount;
        CharactersNeeded = charactersNeeded;
    }

    /// <summary>
    /// Whether shortcut mode or QuickPick is currently active.
    /// </summary>
    public bool IsActive { get; }

    /// <summary>
    /// What has been typed (e.g., ".cc.v" for shortcuts, "?john" for QuickPick).
    /// </summary>
    public string Filter { get; }

    /// <summary>
    /// The number of shortcuts or clips matching the current filter.
    /// </summary>
    public int MatchCount { get; }

    /// <summary>
    /// How many more characters must be typed before anything is filtered.
    /// </summary>
    public int CharactersNeeded { get; }
}
