using ClipMate.Core.Models.Search;

namespace ClipMate.Core.Helpers;

/// <summary>
/// The words a search looks for, to highlight them in the clips it finds.
/// </summary>
public static class SearchWords
{
    /// <summary>
    /// What <paramref name="filters" /> look for in the text and title of clips: the parts between commas, without the
    /// wildcards search allows (% anywhere, * at the end). A part with a wildcard inside it gives the words on both sides.
    /// </summary>
    public static IReadOnlyList<string> From(SearchFilters filters)
    {
        ArgumentNullException.ThrowIfNull(filters);
        return new[] { filters.TextContentQuery, filters.TitleQuery }
            .OfType<string>()
            .SelectMany(p => p.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .SelectMany(p => (p.EndsWith('*') ? p[..^1] : p).Split('%', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
