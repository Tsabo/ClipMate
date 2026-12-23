namespace ClipMate.App.Helpers;

/// <summary>
/// The sort keys a start and a step give.
/// </summary>
public static class ResequencedSortKeys
{
    /// <summary>
    /// The last clip's sort key, or null if the step is 0 or a sort key would be out of range.
    /// </summary>
    public static int? Last(decimal start, decimal step, int clipCount)
    {
        if (step == 0 || !IsSortKey(start) || !IsSortKey(step))
            return null;

        var last = start + step * (clipCount - 1);
        return IsSortKey(last)
            ? (int)last
            : null;
    }

    private static bool IsSortKey(decimal value) => value is >= int.MinValue and <= int.MaxValue;
}
