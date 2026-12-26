using System.Windows.Threading;
using ClipMate.App.Helpers;
using TUnit.Core.Executors;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// Exiting waits for the settings to be saved, which needs the thread that waits.
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class DispatcherWaitTests
{
    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task For_TaskThatNeedsThisThread_ReturnsOnceItHasFinished()
    {
        // Arrange
        var isSaved = false;
        var dispatcher = Dispatcher.CurrentDispatcher;

        // Act
        DispatcherWait.For(SaveAsync(), TimeSpan.FromSeconds(30));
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
    public async Task For_TaskThatFails_ReturnsWithoutThrowing()
    {
        // Arrange
        var save = FailAsync();

        // Act
        DispatcherWait.For(save, TimeSpan.FromSeconds(30));

        // Assert
        await Assert.That(save.IsFaulted).IsTrue();
        return;

        static async Task FailAsync()
        {
            await Task.Delay(50).ConfigureAwait(false);
            throw new InvalidOperationException("The disk is full");
        }
    }
}
