using ClipMate.App.Helpers;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// Which start and step Resequence Sort Keys accepts.
/// </summary>
public class ResequencedSortKeysTests : TestFixtureBase
{
    [Test]
    [Arguments(10000, -10, 3, 9980)]
    [Arguments(1000, 10, 3, 1020)]
    [Arguments(10, -10, 3, -10)]
    [Arguments(500, 7, 1, 500)]
    [Arguments(int.MaxValue, -1, 2, int.MaxValue - 1)]
    public async Task Last_IsTheStartPlusAStepForEachClipAfterTheFirst(int start, int step, int clipCount, int expected) =>
        await Assert.That(ResequencedSortKeys.Last(start, step, clipCount)).IsEqualTo(expected);

    [Test]
    [Arguments(1000, 0, 3)]
    [Arguments(int.MaxValue, 1, 2)]
    [Arguments(int.MinValue, -1, 2)]
    public async Task Last_ZeroStepOrOutOfRange_IsNull(int start, int step, int clipCount) =>
        await Assert.That(ResequencedSortKeys.Last(start, step, clipCount)).IsNull();
}
