using System.Windows.Threading;
using ClipMate.Core.Events;
using CommunityToolkit.Mvvm.Messaging;

namespace ClipMate.App.Helpers;

/// <summary>
/// Saves the text editors' unsaved edits before ClipMate exits.
/// </summary>
public static class ClipEditsAtExit
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Returns once the edits are saved. Exiting can't wait for a task, and saving needs the UI thread, so its events are
    /// handled meanwhile. An editor that doesn't answer can't keep ClipMate from exiting.
    /// </summary>
    public static void Save(IMessenger messenger) => Save(messenger, _timeout);

    internal static void Save(IMessenger messenger, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(messenger);

        var request = new SaveClipEditsRequest();
        messenger.Send(request);
        var saved = request.Completion;
        if (saved.IsCompleted)
            return;

        var frame = new DispatcherFrame();
        _ = Task.WhenAny(saved, Task.Delay(timeout)).ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
    }
}
