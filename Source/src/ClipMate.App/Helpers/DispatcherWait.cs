using System.Windows.Threading;

namespace ClipMate.App.Helpers;

/// <summary>
/// Waits for a task on the UI thread while ClipMate exits, when awaiting it would let the process end first.
/// </summary>
public static class DispatcherWait
{
    /// <summary>
    /// Returns once <paramref name="task" /> has finished, successfully or not, or after <paramref name="timeout" />. The
    /// UI thread's events are handled meanwhile, because the task may need that thread itself.
    /// </summary>
    public static void For(Task task, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (task.IsCompleted)
            return;

        var frame = new DispatcherFrame();
        _ = Task.WhenAny(task, Task.Delay(timeout)).ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
    }
}
