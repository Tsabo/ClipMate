using ClipMate.Core.Models;

namespace ClipMate.Core.Services.Abstractions;

/// <summary>
/// Checks spelling with the spell checker built into Windows, in the user's language, sharing Windows' own custom
/// dictionary (words added here are known to other programs that use it, and the other way round).
/// </summary>
public interface ISpellCheckService
{
    /// <summary>
    /// Whether a spell checker is available: Windows has a dictionary for the user's language (or for English).
    /// </summary>
    bool IsAvailable { get; }

    /// <summary>
    /// The language checked, such as "en-US", or null when no spell checker is available.
    /// </summary>
    string? LanguageTag { get; }

    /// <summary>
    /// Finds the misspellings in text, in order.
    /// </summary>
    IReadOnlyList<SpellingError> Check(string text);

    /// <summary>
    /// Suggests corrections for a misspelled word, best first.
    /// </summary>
    IReadOnlyList<string> Suggest(string word);

    /// <summary>
    /// Adds a word to the user's custom dictionary, so it is no longer a misspelling.
    /// </summary>
    void AddToDictionary(string word);

    /// <summary>
    /// Stops treating a word as a misspelling until ClipMate exits.
    /// </summary>
    void Ignore(string word);
}
