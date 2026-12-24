namespace ClipMate.Core.Models;

/// <summary>
/// How a clip list is sorted.
/// </summary>
/// <param name="Column">The column sorted by.</param>
/// <param name="Ascending">Whether the smallest value comes first.</param>
public sealed record ClipListSort(ClipListColumn Column, bool Ascending)
{
    /// <summary>
    /// The ID column of ClipMate 7. Its sort keys are 100 times the IDs, so sorting by one is sorting by the other.
    /// </summary>
    private const int _clipMate7IdColumn = 6;

    /// <summary>
    /// How a collection is sorted until the user picks something else: by sort key, newest first, as in ClipMate 7.
    /// </summary>
    public static ClipListSort Default { get; } = new(ClipListColumn.SortKey, false);

    /// <summary>
    /// Reads <see cref="Collection.SortColumn" />, where a negative number sorts descending, as in ClipMate 7.
    /// </summary>
    public static ClipListSort FromStored(int sortColumn)
    {
        // Math.Abs(int.MinValue) throws, and it names no column anyway
        var number = sortColumn == int.MinValue
            ? 0
            : Math.Abs(sortColumn);

        var column = number == _clipMate7IdColumn
            ? ClipListColumn.SortKey
            : (ClipListColumn)number;

        return Enum.IsDefined(column)
            ? new ClipListSort(column, sortColumn > 0)
            : Default;
    }

    /// <summary>
    /// The number <see cref="FromStored" /> reads.
    /// </summary>
    public int ToStored() => Ascending
        ? (int)Column
        : -(int)Column;

    /// <summary>
    /// Puts <paramref name="clips" /> in the order the list shows them. Clips with the same value keep their order.
    /// </summary>
    public IReadOnlyList<Clip> Order(IEnumerable<Clip> clips)
    {
        ArgumentNullException.ThrowIfNull(clips);

        return Column switch
        {
            ClipListColumn.Title => OrderBy(p => p.DisplayTitle, StringComparer.CurrentCulture),
            ClipListColumn.SortKey => OrderBy(p => p.SortKey, Comparer<int>.Default),
            ClipListColumn.CapturedAt => OrderBy(p => p.CapturedAt, Comparer<DateTimeOffset>.Default),
            ClipListColumn.Size => OrderBy(p => p.Size, Comparer<int>.Default),
            ClipListColumn.Source => OrderBy(p => p.SourceDisplay, StringComparer.CurrentCulture),
            ClipListColumn.User => OrderBy(p => p.UserDisplay, StringComparer.CurrentCulture),
            ClipListColumn.SourceUrl => OrderBy(p => p.SourceUrl, StringComparer.CurrentCulture),
            var _ => clips.ToList(),
        };

        List<Clip> OrderBy<TKey>(Func<Clip, TKey> key, IComparer<TKey> comparer) => (Ascending
            ? clips.OrderBy(key, comparer)
            : clips.OrderByDescending(key, comparer)).ToList();
    }
}
