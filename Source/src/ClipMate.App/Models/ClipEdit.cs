using ClipMate.Core.Models;

namespace ClipMate.App.Models;

/// <summary>
/// An edit made in the text editor that isn't saved yet. It names the clip it was made in, so it can still be saved there
/// once the editor shows another.
/// </summary>
/// <param name="DatabaseKey">The Database of the clip.</param>
/// <param name="ClipId">The clip that was edited.</param>
/// <param name="ClipDataId">The clip's text format that was edited.</param>
/// <param name="Blob">The text as the editor loaded it, which is kept current.</param>
/// <param name="PreviousText">The clip's text before this edit.</param>
public sealed record ClipEdit(string DatabaseKey, Guid ClipId, Guid ClipDataId, BlobTxt Blob, string PreviousText)
{
    /// <summary>The new text, or null if it wasn't changed.</summary>
    public string? Text { get; init; }

    /// <summary>The new syntax highlighting language, or null if it wasn't changed.</summary>
    public string? Language { get; init; }
}
