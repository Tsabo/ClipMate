using ClipMate.Core.Helpers;

namespace ClipMate.Tests.Unit.Helpers;

public class SortKeyPlacementTests
{
    [Test]
    [Arguments("100,900*,200", true, "100,150,200")]
    [Arguments("200,900*,100", false, "200,150,100")]
    [Arguments("100,900*,800*,200", true, "100,133,166,200")]
    [Arguments("100,200,50*", true, "100,200,210")]
    [Arguments("200,100,900*", false, "200,100,90")]
    [Arguments("50*,300,200", false, "310,300,200")]
    [Arguments("100,200", true, "100,200")]
    public async Task Place_RoomBetweenTheNeighbors_ChangesOnlyTheMovedClips(string keys, bool ascending, string expected) =>
        await Assert.That(Place(keys, ascending)).IsEqualTo(expected);

    [Test]
    [Arguments("100,101,900*,102,200", true)]
    [Arguments("200,102,900*,101,100", false)]
    [Arguments("100,100,900*,100,100", true)]
    [Arguments("5*,2147483647,300", false)]
    [Arguments("-2147483648,2147483647,5*", true)]
    [Arguments("1,2,3,4,9*,8*,7*,6*,5,6,7,8", true)]
    public async Task Place_NoRoomBetweenTheNeighbors_StillGivesTheOrderAsked(string keys, bool ascending)
    {
        // Act
        var placed = Place(keys, ascending).Split(',').Select(int.Parse).ToList();

        // Assert
        var sorted = ascending
            ? placed.Order()
            : placed.OrderDescending();

        await Assert.That(placed).IsEquivalentTo(sorted, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(placed.Distinct().Count()).IsEqualTo(placed.Count);
    }

    [Test]
    public async Task Place_NoRoomBetweenTheNeighbors_LeavesClipsFurtherAwayAlone() =>
        await Assert.That(Place("100,200,201,900*,202,300,400", true)).IsEqualTo("100,200,225,250,275,300,400");

    /// <summary>
    /// Places the clips whose sort key ends in *.
    /// </summary>
    private static string Place(string keys, bool ascending)
    {
        var items = keys.Split(',');
        return string.Join(",", SortKeyPlacement.Place(
            items.Select(p => int.Parse(p.TrimEnd('*'))).ToList(),
            items.Select(p => p.EndsWith('*')).ToList(),
            ascending));
    }
}
