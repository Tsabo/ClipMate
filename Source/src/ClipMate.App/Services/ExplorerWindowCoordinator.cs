using System.Windows.Threading;
using ClipMate.Core.Events;
using ClipMate.Platform.Helpers;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.Services;

/// <summary>
/// Opens ClipMate Explorer whenever something asks for it with <see cref="ShowExplorerWindowEvent" />, creating the
/// window if nothing has yet, and prepares it in the background so that it opens at once.
/// </summary>
public sealed class ExplorerWindowCoordinator : IRecipient<ShowExplorerWindowEvent>, IDisposable
{
    private readonly Func<IExplorerWindow> _getWindow;
    private readonly ILogger<ExplorerWindowCoordinator> _logger;
    private readonly IMessenger _messenger;
    private bool _isStarted;
    private bool _isWanted;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExplorerWindowCoordinator" /> class and starts listening.
    /// </summary>
    /// <param name="getWindow">Gets the Explorer window, creating it the first time. Called on the UI thread.</param>
    public ExplorerWindowCoordinator(Func<IExplorerWindow> getWindow,
        IMessenger messenger,
        ILogger<ExplorerWindowCoordinator> logger)
    {
        _getWindow = getWindow ?? throw new ArgumentNullException(nameof(getWindow));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _messenger.Register(this);
    }

    /// <inheritdoc />
    public void Dispose() => _messenger.UnregisterAll(this);

    /// <summary>
    /// Shows Explorer, once the message that asked for it has been handled.
    /// </summary>
    public void Receive(ShowExplorerWindowEvent message) => UiThread.Queue(() =>
    {
        try
        {
            Show();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to show Explorer");
        }
    });

    /// <summary>
    /// Opens Explorer from now on, and right away if it was asked for while ClipMate was still starting. Called on the
    /// UI thread once the databases are open.
    /// </summary>
    /// <param name="show">Whether ClipMate starts with Explorer open.</param>
    /// <param name="prepare">Whether to prepare Explorer in the background if it isn't shown.</param>
    public void Start(bool show, bool prepare)
    {
        _isStarted = true;
        if (show || _isWanted)
            Show();
        else if (prepare)
            PrepareWhenIdle();
    }

    private void Show()
    {
        if (!_isStarted)
        {
            _logger.LogDebug("Explorer was asked for while ClipMate is starting; it opens when startup is done");
            _isWanted = true;

            return;
        }

        using var fullSpeed = FullSpeed.Begin();
        _getWindow().ShowAsBefore();
        _logger.LogDebug("Explorer shown");
    }

    // In two steps, so that a hotkey or a click on the tray icon is handled in between
    private void PrepareWhenIdle() => UiThread.Queue(() =>
    {
        TryPrepare(() => _ = _getWindow());
        UiThread.Queue(() => TryPrepare(() =>
        {
            _getWindow().Prepare();
            _logger.LogDebug("Explorer prepared");
        }), DispatcherPriority.ApplicationIdle);
    }, DispatcherPriority.ApplicationIdle);

    // Explorer still opens if this fails, only more slowly
    private void TryPrepare(Action step)
    {
        try
        {
            using var fullSpeed = FullSpeed.Begin();
            step();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not prepare Explorer in the background");
        }
    }
}
