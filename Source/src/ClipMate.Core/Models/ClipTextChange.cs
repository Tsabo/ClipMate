namespace ClipMate.Core.Models;

/// <summary>
/// What a change to a clip's text replaced, so it can be undone.
/// </summary>
/// <param name="ClipId">The clip that was changed.</param>
/// <param name="PreviousText">Its text before the change.</param>
/// <param name="PreviousTitle">Its title before the change; the same as <paramref name="ChangedTitle" /> if it didn't change.</param>
/// <param name="ChangedTitle">The title the change gave it. A title set since then is left alone.</param>
public sealed record ClipTextChange(Guid ClipId, string PreviousText, string? PreviousTitle, string? ChangedTitle);
