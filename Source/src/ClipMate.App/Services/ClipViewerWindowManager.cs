using ClipMate.App.ViewModels;
using ClipMate.App.Views;
using ClipMate.Core.Events;
using CommunityToolkit.Mvvm.Messaging;

namespace ClipMate.App.Services;

/// <summary>
/// Singleton service for managing ClipViewerWindow instance.
/// Subscribes to ClipSelectedEvent for auto-follow functionality, and to
/// ViewClipRequestedEvent for the View Clip In Floating Window hotkey.
/// </summary>
public class ClipViewerWindowManager : IClipViewerWindowManager, IRecipient<ClipSelectedEvent>, IRecipient<ViewClipRequestedEvent>
{
    private readonly IMessenger _messenger;
    private readonly Func<ClipViewerViewModel> _viewModelFactory;
    private readonly WindowVisibilityControllerFactory _visibilityFactory;

    // Track last selected clip for ToggleVisibility
    private Guid? _lastSelectedClipId;
    private string? _lastSelectedDatabaseKey;
    private ClipViewerWindow? _window;

    public ClipViewerWindowManager(Func<ClipViewerViewModel> viewModelFactory, IMessenger messenger, WindowVisibilityControllerFactory visibilityFactory)
    {
        _viewModelFactory = viewModelFactory ?? throw new ArgumentNullException(nameof(viewModelFactory));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _visibilityFactory = visibilityFactory ?? throw new ArgumentNullException(nameof(visibilityFactory));

        // Register to receive clip selection events and the View Clip hotkey
        _messenger.Register<ClipSelectedEvent>(this);
        _messenger.Register<ViewClipRequestedEvent>(this);
    }

    /// <inheritdoc />
    public bool IsOpen => _window?.IsVisible == true;

    /// <inheritdoc />
    public void ShowClipViewer(Guid clipId, string? databaseKey = null)
    {
        EnsureWindow();
        _window!.LoadAndShow(clipId, databaseKey);
    }

    /// <inheritdoc />
    public void UpdateClipViewer(Guid clipId, string? databaseKey = null)
    {
        if (_window == null || !IsOpen)
            return;

        _window.UpdateClip(clipId, databaseKey);
    }

    /// <inheritdoc />
    public void ToggleVisibility()
    {
        // If window is open, hide it
        if (IsOpen)
        {
            CloseClipViewer();
            return;
        }

        // Otherwise, show with current selection
        if (_lastSelectedClipId.HasValue)
            ShowClipViewer(_lastSelectedClipId.Value, _lastSelectedDatabaseKey);
        else
        {
            EnsureWindow();
            _window?.Show();
            _window?.Activate();
        }
    }

    /// <inheritdoc />
    public void CloseClipViewer()
    {
        _window?.Hide();
    }

    /// <summary>
    /// Handles clip selection events for auto-follow functionality.
    /// Updates the floating viewer when visible and not pinned.
    /// </summary>
    public void Receive(ClipSelectedEvent message)
    {
        // Always track the last selection for ToggleVisibility
        _lastSelectedClipId = message.SelectedClip?.Id;
        _lastSelectedDatabaseKey = message.DatabaseKey;

        // Skip update if window not visible or no clip selected
        // Note: UpdateClipViewer will check the control's IsTacked state
        if (!IsOpen || message.SelectedClip == null)
            return;

        // Use UpdateClipViewer to avoid stealing focus during auto-follow
        UpdateClipViewer(message.SelectedClip.Id, message.DatabaseKey);
    }

    /// <summary>
    /// Handles the View Clip In Floating Window hotkey, which works like F2:
    /// opens the viewer with the selected clip, or closes it if it is open.
    /// </summary>
    public void Receive(ViewClipRequestedEvent message) => ToggleVisibility();

    private void EnsureWindow()
    {
        if (_window != null)
            return;

        _window = new ClipViewerWindow(_viewModelFactory(), this);
        // Lives as long as the window: it follows the window's and the application's events
        _ = _visibilityFactory.Create(_window, p => p.ClipViewerVisibility, "Clip Viewer");
    }
}
