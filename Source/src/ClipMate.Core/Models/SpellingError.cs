namespace ClipMate.Core.Models;

/// <summary>
/// A misspelling found in some text.
/// </summary>
/// <param name="Start">Where the word starts in the text.</param>
/// <param name="Length">The word's length.</param>
/// <param name="Word">The misspelled word.</param>
/// <param name="Action">What the spell checker suggests doing about it.</param>
/// <param name="Replacement">For <see cref="SpellingAction.Replace" />, the word to put in its place.</param>
public record SpellingError(int Start, int Length, string Word, SpellingAction Action, string? Replacement = null);

/// <summary>
/// What to do about a misspelling, as Windows' spell checker reports it.
/// </summary>
public enum SpellingAction
{
    /// <summary>Offer the spell checker's suggestions.</summary>
    GetSuggestions = 1,

    /// <summary>Replace it with <see cref="SpellingError.Replacement" />, a known misspelling.</summary>
    Replace = 2,

    /// <summary>Delete it, such as the second of a repeated word.</summary>
    Delete = 3,
}
