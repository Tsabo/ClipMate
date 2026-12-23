namespace ClipMate.Core.Helpers;

/// <summary>
/// Works out the sort keys that put clips where the user dropped them.
/// </summary>
public static class SortKeyPlacement
{
    /// <summary>
    /// How far apart sort keys are past the first or last clip, as in ClipMate 7.
    /// </summary>
    private const int _stepPastTheEnd = 10;

    /// <summary>
    /// The new sort keys of a list whose clips <paramref name="isMoved" /> says were moved. Each gets one between its
    /// neighbors': a clip dropped between 100 and 200 gets 150. The others keep theirs, unless there are no numbers left
    /// between the neighbors; then as few as possible of the clips around are renumbered too.
    /// </summary>
    /// <param name="sortKeys">The current sort keys, in the order the clips are to have.</param>
    /// <param name="isMoved">For each clip, whether it was moved. The moved clips are next to each other.</param>
    /// <param name="ascending">Whether the first clip is to have the lowest sort key.</param>
    public static IReadOnlyList<int> Place(IReadOnlyList<int> sortKeys, IReadOnlyList<bool> isMoved, bool ascending)
    {
        ArgumentNullException.ThrowIfNull(sortKeys);
        ArgumentNullException.ThrowIfNull(isMoved);

        var keys = sortKeys.ToArray();
        var moved = isMoved.ToArray();
        if (!ascending)
        {
            Array.Reverse(keys);
            Array.Reverse(moved);
        }

        var first = Array.IndexOf(moved, true);
        if (first < 0)
            return sortKeys;

        // Everything from first up to end is renumbered
        var end = Array.LastIndexOf(moved, true) + 1;
        var (low, high) = GetBounds(keys, first, end);
        for (var growDown = true; high - low <= end - first && (first > 0 || end < keys.Length); growDown = !growDown)
        {
            if (first > 0 && (growDown || end == keys.Length))
                first--;
            else
                end++;

            (low, high) = GetBounds(keys, first, end);
        }

        var count = end - first;
        for (var i = 0; i < count; i++)
            keys[first + i] = (int)(low + (high - low) * (i + 1) / (count + 1));

        if (!ascending)
            Array.Reverse(keys);

        return keys;
    }

    /// <summary>
    /// The numbers the new sort keys must be between, neither included.
    /// </summary>
    private static (long Low, long High) GetBounds(int[] keys, int first, int end)
    {
        var span = (end - first + 1L) * _stepPastTheEnd;
        return (first > 0, end < keys.Length) switch
        {
            (true, true) => (keys[first - 1], keys[end]),
            (true, false) => (keys[first - 1], Math.Min(keys[first - 1] + span, int.MaxValue + 1L)),
            (false, true) => (Math.Max(keys[end] - span, int.MinValue - 1L), keys[end]),
            (false, false) => (0, span),
        };
    }
}
