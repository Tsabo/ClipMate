using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Networking;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data.Services;
using ClipMate.Platform.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for ClipViewerWindow - manages clip viewing state and operations.
/// </summary>
public partial class ClipViewerViewModel : ObservableObject,
    IRecipient<ClipCacheExpiredMessage>,
    IRecipient<ClipUpdatedMessage>
{
    #region Constructor

    public ClipViewerViewModel(IDatabaseManager databaseManager,
        IDatabases databases,
        IClipService clipService,
        IMessenger messenger,
        ILogger<ClipViewerViewModel> logger)
    {
        _databaseManager = databaseManager ?? throw new ArgumentNullException(nameof(databaseManager));
        _databases = databases ?? throw new ArgumentNullException(nameof(databases));
        _clipService = clipService ?? throw new ArgumentNullException(nameof(clipService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        ArgumentNullException.ThrowIfNull(messenger);
        messenger.Register<ClipCacheExpiredMessage>(this);
        messenger.Register<ClipUpdatedMessage>(this);
    }

    #endregion

    #region Fields

    private readonly IClipService _clipService;
    private readonly IDatabaseManager _databaseManager;
    private readonly IDatabases _databases;
    private readonly ILogger<ClipViewerViewModel> _logger;
    private string? _currentDatabaseKey;

    #endregion

    #region Observable Properties

    /// <summary>
    /// The clip currently being viewed.
    /// </summary>
    [ObservableProperty]
    private Clip? _currentClip;

    /// <summary>
    /// The ID of the clip to load.
    /// </summary>
    [ObservableProperty]
    private Guid? _clipId;

    /// <summary>
    /// Indicates if data is being loaded.
    /// </summary>
    [ObservableProperty]
    private bool _isLoading;

    /// <summary>
    /// Title for the window (derived from clip data).
    /// </summary>
    [ObservableProperty]
    private string _windowTitle = "Clip Viewer";

    #endregion

    #region Messages

    /// <summary>
    /// The clip shown may have been locked: the window title must not keep its decrypted title.
    /// </summary>
    public void Receive(ClipCacheExpiredMessage message) => RefreshWindowTitle(message.ClipId, null);

    /// <summary>
    /// The clip shown may have been unlocked or renamed.
    /// </summary>
    public void Receive(ClipUpdatedMessage message) => RefreshWindowTitle(message.ClipId, message.Title);

    private void RefreshWindowTitle(Guid clipId, string? title) => UiThread.Run(() =>
    {
        if (CurrentClip is not { } clip || clip.Id != clipId)
            return;

        if (title != null && !clip.Encrypted)
            clip.Title = title;

        UpdateWindowTitle();
    });

    private void UpdateWindowTitle()
    {
        if (CurrentClip == null)
        {
            WindowTitle = "Clip Viewer - Not Found";
            return;
        }

        _clipService.ShowLockState([CurrentClip]);
        var title = CurrentClip.Encrypted ? CurrentClip.DisplayTitle : CurrentClip.Title;
        var timestamp = CurrentClip.CapturedAtDisplay.ToString("g"); // General short date/time
        WindowTitle = string.IsNullOrWhiteSpace(title)
            ? "Clip Viewer - " + timestamp
            : "Clip Viewer - " + title + " (" + timestamp + ")";
    }

    #endregion

    #region Commands

    /// <summary>
    /// Loads a clip by ID from the specified database.
    /// </summary>
    /// <param name="args">Tuple of (clipId, databaseKey).</param>
    [RelayCommand]
    private async Task LoadClipAsync((Guid ClipId, string? DatabaseKey) args)
    {
        ClipId = args.ClipId;
        _currentDatabaseKey = args.DatabaseKey;
        IsLoading = true;

        try
        {
            Clip? clip = null;

            // Read it from its Database, local or remote
            if (!string.IsNullOrEmpty(_currentDatabaseKey))
                clip = (await _databases.Get(_currentDatabaseKey).GetClipContentAsync(args.ClipId))?.Clip;

            // If no database key provided, try all loaded databases
            if (clip == null && string.IsNullOrEmpty(args.DatabaseKey))
            {
                foreach (var (dbKey, context) in _databaseManager.CreateAllDatabaseContexts())
                {
                    await using (context)
                    {
                        clip = await context.Clips.FindAsync(args.ClipId);
                        if (clip == null)
                            continue;

                        _currentDatabaseKey = dbKey;
                        break;
                    }
                }
            }

            CurrentClip = clip;

            UpdateWindowTitle();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading clip {ClipId} from database {DatabaseKey}", args.ClipId, _currentDatabaseKey);
            WindowTitle = "Clip Viewer - Error";
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// Refreshes the current clip data.
    /// </summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (ClipId.HasValue)
            await LoadClipAsync((ClipId.Value, _currentDatabaseKey));
    }

    #endregion
}
