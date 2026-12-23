using ClipMate.App.Models;
using ClipMate.App.Services;
using ClipMate.Core.Models;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// An edit is saved to the clip it was made in, whatever the editor shows by then.
/// </summary>
public class PendingClipEditsTests
{
    private readonly List<(ClipEdit Edit, bool PutOnClipboard)> _saved = [];

    [Test]
    public async Task SaveAsync_EditsOfTwoClips_SavesEachToItsOwnClipInOrder()
    {
        // Arrange
        var edits = CreateEdits();
        var first = CreateEdit();
        var second = CreateEdit();
        edits.Add(first with { Text = "first" });
        edits.Add(second with { Text = "second" });

        // Act
        await edits.SaveAsync(false);

        // Assert
        await Assert.That(string.Join(", ", _saved.Select(p => $"{p.Edit.ClipId}: {p.Edit.Text}")))
            .IsEqualTo($"{first.ClipId}: first, {second.ClipId}: second");
        await Assert.That(_saved.Any(p => p.PutOnClipboard)).IsFalse();
    }

    [Test]
    public async Task Add_AnotherEditOfTheClip_KeepsTheLatestTextAndTheLanguage()
    {
        // Arrange
        var edits = CreateEdits();
        var edit = CreateEdit();
        edits.Add(edit with { Text = "a" });
        edits.Add(edit with { Language = "sql" });
        edits.Add(edit with { Text = "ab" });

        // Act
        await edits.SaveAsync(true);

        // Assert
        await Assert.That(_saved.Count).IsEqualTo(1);
        await Assert.That(_saved[0].Edit.Text).IsEqualTo("ab");
        await Assert.That(_saved[0].Edit.Language).IsEqualTo("sql");
    }

    [Test]
    public async Task SaveAsync_WhileAnEditIsSaved_WaitsForItAndForWhatWasTypedMeanwhile()
    {
        // Arrange
        var storing = new TaskCompletionSource();
        var stored = new List<string?>();
        var edits = new PendingClipEdits(async (p, _) =>
        {
            await storing.Task;
            stored.Add(p.Text);
        });
        var edit = CreateEdit();
        edits.Add(edit with { Text = "a" });
        var firstSave = edits.SaveAsync(true);
        edits.Add(edit with { Text = "ab" });

        // Act: the editor is about to show another clip
        var saveBeforeLoading = edits.SaveAsync(false);
        var hasWaited = !saveBeforeLoading.IsCompleted;
        storing.SetResult();
        await Task.WhenAll(firstSave, saveBeforeLoading);

        // Assert
        await Assert.That(hasWaited).IsTrue();
        await Assert.That(string.Join(", ", stored)).IsEqualTo("a, ab");
    }

    [Test]
    public async Task SaveAsync_AfterDiscard_DoesNotSaveTheClipsEdit()
    {
        // Arrange
        var edits = CreateEdits();
        var undone = CreateEdit();
        var kept = CreateEdit();
        edits.Add(undone with { Text = "undone" });
        edits.Add(kept with { Text = "kept" });

        // Act
        edits.Discard(undone.ClipId);
        await edits.SaveAsync(true);

        // Assert
        await Assert.That(string.Join(", ", _saved.Select(p => p.Edit.Text))).IsEqualTo("kept");
    }

    private PendingClipEdits CreateEdits() => new((p, putOnClipboard) =>
    {
        _saved.Add((p, putOnClipboard));
        return Task.CompletedTask;
    });

    private static ClipEdit CreateEdit() => new("db", Guid.NewGuid(), Guid.NewGuid(), new BlobTxt(), string.Empty);
}
