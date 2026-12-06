namespace ClipMate.Core.Events;

/// <summary>
/// Sent by Edit > Check Spelling (F7). The text editor of the active window checks its clip's spelling and sets
/// <see cref="Handled" />; if none did, there was no text editor showing a clip.
/// </summary>
public sealed class CheckSpellingRequestedEvent
{
    /// <summary>Whether a text editor took the request.</summary>
    public bool Handled { get; set; }
}
