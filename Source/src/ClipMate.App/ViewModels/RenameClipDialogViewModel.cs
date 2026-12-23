using ClipMate.Core.Events;
using ClipMate.Data.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for the Rename Clip dialog.
/// </summary>
public partial class RenameClipDialogViewModel : ObservableObject
{
    private static string? _lastPrefix; // Static to persist between dialog invocations
    private readonly ILogger<RenameClipDialogViewModel> _logger;
    private readonly IMessenger _messenger;
    private readonly ShortcutService _shortcutService;

    [ObservableProperty]
    private bool _carryOverLastPrefix;

    private Guid _clipId;
    private bool _isEncrypted;
    private string? _originalTitle;
    private string? _databaseKey;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    private string? _shortCut;

    [ObservableProperty]
    private string? _title;

    public RenameClipDialogViewModel(ShortcutService shortcutService, IMessenger messenger, ILogger<RenameClipDialogViewModel> logger)
    {
        _shortcutService = shortcutService ?? throw new ArgumentNullException(nameof(shortcutService));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// The title to save, or null to leave the stored one alone: the title of an encrypted clip is stored encrypted, so the
    /// readable one shown here is saved only if it was changed.
    /// </summary>
    public string? TitleToSave => _isEncrypted && Title == _originalTitle ? null : Title;

    public bool CanSave => ShortCut is not { Length: > 64 };

    /// <summary>
    /// Initializes the dialog with the clip's current data.
    /// </summary>
    /// <param name="clipId">The clip ID.</param>
    /// <param name="databaseKey">The database key.</param>
    /// <param name="currentTitle">The current title.</param>
    /// <param name="currentShortcut">The current shortcut (if any).</param>
    /// <param name="isEncrypted">Whether the clip is encrypted.</param>
    public Task InitializeAsync(Guid clipId, string databaseKey, string? currentTitle, string? currentShortcut, bool isEncrypted = false)
    {
        _isEncrypted = isEncrypted;
        _originalTitle = currentTitle;
        _clipId = clipId;
        _databaseKey = databaseKey;
        Title = currentTitle;
        ShortCut = currentShortcut;

        _logger.LogDebug("Initialized with ClipId={ClipId}, DatabaseKey='{DatabaseKey}', Title='{Title}', Shortcut='{Shortcut}'", 
            clipId, databaseKey, currentTitle, currentShortcut);

        // Apply "Carry Over Last Prefix" logic if enabled and there's a last prefix
        if (CarryOverLastPrefix && !string.IsNullOrEmpty(_lastPrefix) && string.IsNullOrEmpty(currentShortcut))
            ShortCut = _lastPrefix;

        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task OkAsync()
    {
        if (string.IsNullOrEmpty(_databaseKey))
            return;

        // Extract and save the prefix if CarryOverLastPrefix is enabled
        if (CarryOverLastPrefix && !string.IsNullOrEmpty(ShortCut))
        {
            var lastDotIndex = ShortCut.LastIndexOf('.');
            _lastPrefix = lastDotIndex > 0
                ? ShortCut[..(lastDotIndex + 1)]
                : null; // Include the dot
        }

        // Update or delete the shortcut (service handles missing table internally)
        _logger.LogDebug("Calling UpdateClipShortcutAsync with ClipId={ClipId}, DatabaseKey='{DatabaseKey}', Shortcut='{Shortcut}', Title='{Title}'", 
            _clipId, _databaseKey, ShortCut, Title);
        await _shortcutService.UpdateClipShortcutAsync(_databaseKey, _clipId, ShortCut, TitleToSave);

        // Send message to notify all listeners that the clip was updated
        _messenger.Send(new ClipUpdatedMessage(_clipId, TitleToSave));
    }

    [RelayCommand]
    private void Cancel()
    {
        // Dialog will be closed by IsCancel binding
    }

    [RelayCommand]
    private void Help()
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "https://jeremy.browns.info/ClipMate/user-interface/cliplist/",
            UseShellExecute = true,
        });
    }

    partial void OnShortCutChanged(string? value)
    {
        // Validate max length (64 characters)
        if (value is { Length: > 64 })
            ShortCut = value[..64];
    }
}
