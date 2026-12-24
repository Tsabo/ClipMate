namespace ClipMate.Core.Events;

/// <summary>
/// Request to give a clip a title taken from its text.
/// </summary>
/// <param name="DatabaseKey">The Database the clip is in.</param>
/// <param name="ClipId">The clip.</param>
/// <param name="Text">The text selected in the clip, of any length.</param>
public sealed record SetClipTitleRequestedEvent(string DatabaseKey, Guid ClipId, string Text);
