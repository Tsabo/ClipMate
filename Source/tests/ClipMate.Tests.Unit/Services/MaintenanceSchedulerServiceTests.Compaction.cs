using System.Reflection;
using ClipMate.Core.Models.Configuration;
using ClipMate.Data.Services;
using FakeItEasy;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// Compaction and optimize steps of the idle maintenance run.
/// </summary>
public partial class MaintenanceSchedulerServiceTests
{
    [Test]
    [Category("RunMaintenance")]
    [Category("Compaction")]
    public async Task RunMaintenance_WithCleanupMethodManual_StillCompactsAndOptimizes()
    {
        // Arrange
        var service = CreateService(CreateConfigWithDatabase(cleanupMethod: CleanupMethod.Manual));
        A.CallTo(() => _mockIdleDetector.IsIdle(A<TimeSpan>.Ignored)).Returns(true);
        var finished = SignalWhenBackupCleanupRuns();

        // Act
        await RunMaintenanceAndWaitAsync(service, finished);

        // Assert
        A.CallTo(() => _mockMaintenanceService.CompactIfNeededAsync(
            A<DatabaseConfiguration>.That.Matches(p => p.Name == "Test Database"), A<CancellationToken>.Ignored)).MustHaveHappenedOnceExactly();

        A.CallTo(() => _mockMaintenanceService.OptimizeAsync(
            A<DatabaseConfiguration>.That.Matches(p => p.Name == "Test Database"), A<CancellationToken>.Ignored)).MustHaveHappenedOnceExactly();

        // Nothing was compacted, so there is no new date to save
        A.CallTo(() => _mockConfigService.SaveAsync(A<CancellationToken>.Ignored)).MustNotHaveHappened();

        service.Dispose();
    }

    [Test]
    [Category("RunMaintenance")]
    [Category("Compaction")]
    public async Task RunMaintenance_WhenDatabaseCompacted_SavesConfiguration()
    {
        // Arrange
        var service = CreateService(CreateConfigWithDatabase());
        A.CallTo(() => _mockIdleDetector.IsIdle(A<TimeSpan>.Ignored)).Returns(true);
        A.CallTo(() => _mockMaintenanceService.CompactIfNeededAsync(A<DatabaseConfiguration>.Ignored, A<CancellationToken>.Ignored))
            .Returns(true);

        var finished = SignalWhenBackupCleanupRuns();

        // Act
        await RunMaintenanceAndWaitAsync(service, finished);

        // Assert
        A.CallTo(() => _mockConfigService.SaveAsync(A<CancellationToken>.Ignored)).MustHaveHappenedOnceExactly();

        service.Dispose();
    }

    [Test]
    [Category("RunMaintenance")]
    [Category("Compaction")]
    public async Task RunMaintenance_WhenSystemNotIdle_DoesNotCompactOrOptimize()
    {
        // Arrange
        var service = CreateService(CreateConfigWithDatabase());
        A.CallTo(() => _mockIdleDetector.IsIdle(A<TimeSpan>.Ignored)).Returns(false);

        // Act - the idle check returns before anything asynchronous, so the call has finished when Invoke returns
        InvokeRunMaintenance(service);

        // Assert
        A.CallTo(() => _mockMaintenanceService.CompactIfNeededAsync(A<DatabaseConfiguration>.Ignored, A<CancellationToken>.Ignored)).MustNotHaveHappened();
        A.CallTo(() => _mockMaintenanceService.OptimizeAsync(A<DatabaseConfiguration>.Ignored, A<CancellationToken>.Ignored)).MustNotHaveHappened();

        service.Dispose();
    }

    /// <summary>
    /// Completes the returned task when the run reaches its last step, cleaning up old backups.
    /// </summary>
    private Task SignalWhenBackupCleanupRuns()
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        A.CallTo(() => _mockMaintenanceService.CleanupOldBackupsAsync(
                A<string>.Ignored, A<int>.Ignored, A<IProgress<string>?>.Ignored, A<CancellationToken>.Ignored))
            .Invokes(() => finished.TrySetResult())
            .Returns(0);

        return finished.Task;
    }

    private static async Task RunMaintenanceAndWaitAsync(MaintenanceSchedulerService service, Task finished)
    {
        InvokeRunMaintenance(service);

        var completed = await Task.WhenAny(finished, Task.Delay(TimeSpan.FromSeconds(10)));
        if (completed != finished)
            throw new TimeoutException("The maintenance run did not reach backup cleanup.");
    }

    private static void InvokeRunMaintenance(MaintenanceSchedulerService service) =>
        typeof(MaintenanceSchedulerService)
            .GetMethod("RunMaintenance", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(service, [null]);
}
