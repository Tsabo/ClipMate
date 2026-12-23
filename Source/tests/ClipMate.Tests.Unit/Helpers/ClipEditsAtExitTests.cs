using System.Windows.Threading;
using ClipMate.App.Helpers;
using ClipMate.Core.Events;
using CommunityToolkit.Mvvm.Messaging;
using TUnit.Core.Executors;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// Exiting waits for the editors to save, but not for ever.
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class ClipEditsAtExitTests
{
    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Save_EditorStillSaving_ReturnsOnceItHasSaved()
    {
        // Arrange: saving needs the thread that waits for it
        var isSaved = false;
        var messenger = new StrongReferenceMessenger();
        var dispatcher = Dispatcher.CurrentDispatcher;
        messenger.Register<SaveClipEditsRequest>(this, (_, request) => request.Add(SaveAsync()));

        // Act
        ClipEditsAtExit.Save(messenger, TimeSpan.FromSeconds(30));
        var wasSaved = isSaved;

        // Assert
        await Assert.That(wasSaved).IsTrue();
        return;

        async Task SaveAsync()
        {
            await Task.Delay(50).ConfigureAwait(false);
            await dispatcher.InvokeAsync(() => isSaved = true);
        }
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Save_EditorDoesNotAnswer_ReturnsAfterTheTimeout()
    {
        // Arrange
        var never = new TaskCompletionSource();
        var messenger = new StrongReferenceMessenger();
        messenger.Register<SaveClipEditsRequest>(this, (_, request) => request.Add(never.Task));

        // Act
        ClipEditsAtExit.Save(messenger, TimeSpan.FromMilliseconds(50));

        // Assert
        await Assert.That(never.Task.IsCompleted).IsFalse();
    }
}
