using ClipMate.Core.Models;
using ClipMate.Data.Services;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// Unit tests for UndoService, which remembers one change to clips' text.
/// </summary>
public class UndoServiceTests : TestFixtureBase
{
    private readonly UndoService _service = new();

    [Test]
    public async Task LastChange_Initially_IsNull() => await Assert.That(_service.LastChange).IsNull();

    [Test]
    public async Task Record_KeepsOnlyTheLatestChange()
    {
        // Act
        _service.Record(CreateChange(Guid.NewGuid()));
        var latest = CreateChange(Guid.NewGuid());
        _service.Record(latest);

        // Assert
        await Assert.That(_service.LastChange).IsSameReferenceAs(latest);
    }

    [Test]
    public async Task Forget_TheLastChange_LeavesNothingToUndo()
    {
        // Arrange
        var change = CreateChange(Guid.NewGuid());
        _service.Record(change);

        // Act
        _service.Forget(change);

        // Assert
        await Assert.That(_service.LastChange).IsNull();
    }

    [Test]
    public async Task Forget_AnOlderChange_KeepsTheNewerOne()
    {
        // Arrange - a change made while the older one was being undone
        var older = CreateChange(Guid.NewGuid());
        var newer = CreateChange(Guid.NewGuid());
        _service.Record(older);
        _service.Record(newer);

        // Act
        _service.Forget(older);

        // Assert
        await Assert.That(_service.LastChange).IsSameReferenceAs(newer);
    }

    [Test]
    public async Task LastChangeChanged_IsRaisedByRecordAndForget()
    {
        // Arrange
        var raised = 0;
        _service.LastChangeChanged += (_, _) => raised++;
        var change = CreateChange(Guid.NewGuid());

        // Act
        _service.Record(change);
        _service.Forget(change);

        // Assert
        await Assert.That(raised).IsEqualTo(2);
    }

    [Test]
    public async Task Includes_OnlyTheClipsChangedInThatDatabase()
    {
        // Arrange
        var clipId = Guid.NewGuid();
        var change = CreateChange(clipId);

        // Assert
        await Assert.That(change.Includes("db", clipId)).IsTrue();
        await Assert.That(change.Includes("other", clipId)).IsFalse();
        await Assert.That(change.Includes("db", Guid.NewGuid())).IsFalse();
        await Assert.That(change.Includes("db", null)).IsFalse();
    }

    private static UndoableTextChange CreateChange(Guid clipId) => new("db", [new ClipTextChange(clipId, "before", null, null)]);
}
