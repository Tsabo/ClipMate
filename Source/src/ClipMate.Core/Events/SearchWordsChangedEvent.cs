namespace ClipMate.Core.Events;

/// <summary>
/// Sent when the clip list starts showing the results of a search, or stops: these words are to be highlighted in the text
/// of its clips.
/// </summary>
/// <param name="Words">The words, or none when the list shows no search results.</param>
public sealed record SearchWordsChangedEvent(IReadOnlyList<string> Words);
