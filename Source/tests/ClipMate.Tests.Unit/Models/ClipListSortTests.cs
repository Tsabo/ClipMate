using ClipMate.Core.Models;

namespace ClipMate.Tests.Unit.Models;

/// <summary>
/// A collection's SortColumn as ClipMate 7 stores it: a column's position in the clip list, negative to sort descending
/// (lvClipsColumnClick and lvClipsCompare, and -2 for a new collection).
/// </summary>
public class ClipListSortTests
{
    [Test]
    [Arguments(1, ClipListColumn.Title, true)]
    [Arguments(-1, ClipListColumn.Title, false)]
    [Arguments(-2, ClipListColumn.SortKey, false)]
    [Arguments(-3, ClipListColumn.CapturedAt, false)]
    [Arguments(4, ClipListColumn.Size, true)]
    [Arguments(5, ClipListColumn.Source, true)]
    [Arguments(-16, ClipListColumn.User, false)]
    [Arguments(17, ClipListColumn.SourceUrl, true)]
    public async Task FromStored_ColumnOfTheList_IsKept(int stored, ClipListColumn column, bool ascending)
    {
        // Act
        var sort = ClipListSort.FromStored(stored);

        // Assert
        await Assert.That(sort).IsEqualTo(new ClipListSort(column, ascending));
        await Assert.That(sort.ToStored()).IsEqualTo(stored);
    }

    [Test]
    [Arguments(6, true)]
    [Arguments(-6, false)]
    public async Task FromStored_ClipMate7IdColumn_SortsBySortKey(int stored, bool ascending) =>
        await Assert.That(ClipListSort.FromStored(stored)).IsEqualTo(new ClipListSort(ClipListColumn.SortKey, ascending));

    [Test]
    [Arguments(0)]
    [Arguments(7)]
    [Arguments(-12)]
    [Arguments(99)]
    [Arguments(int.MinValue)]
    public async Task FromStored_ColumnThatCannotBeSorted_IsTheDefault(int stored) =>
        await Assert.That(ClipListSort.FromStored(stored)).IsEqualTo(ClipListSort.Default);

    [Test]
    [Arguments(ClipListColumn.Title, true, "a,b,c")]
    [Arguments(ClipListColumn.Title, false, "c,b,a")]
    [Arguments(ClipListColumn.SortKey, false, "b,a,c")]
    [Arguments(ClipListColumn.CapturedAt, true, "c,a,b")]
    [Arguments(ClipListColumn.Size, true, "a,c,b")]
    [Arguments(ClipListColumn.Source, true, "a,b,c")]
    public async Task Order_ByColumn_PutsClipsInTheOrderShown(ClipListColumn column, bool ascending, string expected)
    {
        // Arrange
        var day = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Clip[] clips =
        [
            new() { Title = "a", SortKey = 200, CapturedAt = day.AddDays(2), Size = 900 },
            new() { Title = "b", SortKey = 300, CapturedAt = day.AddDays(3), Size = 12_000 },
            new() { Title = "c", SortKey = 100, CapturedAt = day.AddDays(1), Size = 3_000 },
        ];

        // Act
        var ordered = new ClipListSort(column, ascending).Order(clips);

        // Assert
        await Assert.That(string.Join(",", ordered.Select(p => p.Title))).IsEqualTo(expected);
    }
}
