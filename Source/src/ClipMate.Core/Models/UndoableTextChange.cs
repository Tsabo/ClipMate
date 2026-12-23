namespace ClipMate.Core.Models;

/// <summary>
/// One change to the text of one or more clips of a Database: an edit, or a text tool run on the selected clips.
/// </summary>
/// <param name="DatabaseKey">The Database the clips are in.</param>
/// <param name="Clips">The clips that changed.</param>
public sealed record UndoableTextChange(string DatabaseKey, IReadOnlyList<ClipTextChange> Clips)
{
    /// <summary>
    /// Whether this changed the given clip.
    /// </summary>
    public bool Includes(string? databaseKey, Guid? clipId) =>
        DatabaseKey == databaseKey && Clips.Any(p => p.ClipId == clipId);
}
