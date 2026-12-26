using System.Collections.ObjectModel;
using System.Diagnostics;
using ClipMate.App.Models;
using ClipMate.Core.Constants;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for the Clip Properties dialog.
/// </summary>
public partial class ClipPropertiesViewModel : ObservableObject
{
    private readonly IClipService _clipService;
    private readonly ICollectionService _collectionService;
    private readonly IConfigurationService _configurationService;
    private readonly IFolderService _folderService;
    private readonly IMessenger _messenger;
    private readonly ShortcutService _shortcutService;

    [ObservableProperty]
    private DateTimeOffset _capturedAt;

    [ObservableProperty]
    private string _clipId = string.Empty;

    [ObservableProperty]
    private string _collectionId = string.Empty;

    [ObservableProperty]
    private string _collectionName = string.Empty;

    [ObservableProperty]
    private string _creator = string.Empty;

    private string? _databaseKey;

    [ObservableProperty]
    private ObservableCollection<DataFormatInfo> _dataFormats = [];

    [ObservableProperty]
    private bool _encrypted;

    [ObservableProperty]
    private string _encryptionStatusText = string.Empty;

    [ObservableProperty]
    private string _folderName = string.Empty;

    [ObservableProperty]
    private DateTimeOffset? _lastModified;

    [ObservableProperty]
    private int _locale;

    [ObservableProperty]
    private bool _macro;

    private string? _loadedTitle;
    private Clip? _originalClip;

    [ObservableProperty]
    private string? _shortcut;

    [ObservableProperty]
    private int _size;

    [ObservableProperty]
    private int _sortKey;

    [ObservableProperty]
    private string? _sourceUrl;

    [ObservableProperty]
    private string _statusText = "Status: No updates since read from disk.";

    [ObservableProperty]
    private string? _title;

    [ObservableProperty]
    private int? _userId;

    public ClipPropertiesViewModel(IClipService clipService,
        IFolderService folderService,
        ICollectionService collectionService,
        ShortcutService shortcutService,
        IConfigurationService configurationService,
        IMessenger messenger)
    {
        _clipService = clipService ?? throw new ArgumentNullException(nameof(clipService));
        _folderService = folderService ?? throw new ArgumentNullException(nameof(folderService));
        _collectionService = collectionService ?? throw new ArgumentNullException(nameof(collectionService));
        _shortcutService = shortcutService ?? throw new ArgumentNullException(nameof(shortcutService));
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
    }

    /// <summary>
    /// Loads a clip's data into the properties dialog.
    /// </summary>
    /// <param name="clip">The clip to load.</param>
    /// <param name="databaseKey">The Database the clip is in, or null for the active one.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task LoadClipAsync(Clip clip, string? databaseKey = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clip);

        _originalClip = clip;

        _databaseKey = databaseKey ?? _collectionService.GetActiveDatabaseKey();
        if (string.IsNullOrEmpty(_databaseKey))
            throw new InvalidOperationException("No active database key found");

        ClipId = clip.Id.ToString();
        CollectionId = clip.CollectionId?.ToString() ?? string.Empty;

        // Load collection and folder names
        if (clip.CollectionId.HasValue)
        {
            var collections = await _collectionService.GetAllByDatabaseKeyAsync(_databaseKey, cancellationToken);
            var collection = collections.FirstOrDefault(p => p.Id == clip.CollectionId.Value);
            if (collection != null)
                CollectionName = collection.Title;
            else
                CollectionName = "(Unknown Collection)";
        }
        else
            CollectionName = "(No Collection)";

        if (clip.FolderId.HasValue)
        {
            var folder = await _folderService.GetByIdAsync(clip.FolderId.Value, cancellationToken);
            FolderName = folder?.Name ?? "(Unknown Folder)";
        }
        else
            FolderName = "(No Folder)";

        _loadedTitle = clip.Encrypted ? clip.DisplayTitle : clip.Title;
        Title = _loadedTitle;
        SourceUrl = clip.SourceUrl;
        Creator = clip.Creator ?? string.Empty;
        CapturedAt = clip.CapturedAt;
        LastModified = clip.LastModified;
        SortKey = clip.SortKey;
        Locale = clip.Locale;
        Encrypted = clip.Encrypted;
        Macro = clip.Macro;
        Size = clip.Size;
        UserId = clip.UserId;

        // Set encryption status text
        if (clip.Encrypted)
        {
            var algorithm = !string.IsNullOrEmpty(clip.EncryptionMethod)
                ? clip.EncryptionMethod
                : "Unknown";

            var status = clip.IsDecrypted
                ? "🔓 Currently unlocked"
                : "🔒 Currently locked";

            EncryptionStatusText = $"{status} (Algorithm: {algorithm})";
        }
        else
            EncryptionStatusText = "This clip is not encrypted.";

        // Load shortcut from database
        var existingShortcut = await _shortcutService.GetByClipIdAsync(_databaseKey, clip.Id, cancellationToken);
        Shortcut = existingShortcut?.Nickname ?? string.Empty;

        // Load data formats through service layer
        DataFormats.Clear();
        var clipDataFormats = await _clipService.GetClipFormatsAsync(_databaseKey, clip.Id, cancellationToken);

        foreach (var item in clipDataFormats.OrderBy(p => p.FormatName))
        {
            var icon = GetIconForFormat(item.FormatName, item.Format);
            DataFormats.Add(new DataFormatInfo
            {
                Icon = icon,
                FormatName = $"{item.FormatName} (Format: {item.Format}, Size: {item.Size} bytes)",
            });
        }
    }

    [RelayCommand]
    private async Task OkAsync()
    {
        if (_originalClip == null || string.IsNullOrEmpty(_databaseKey))
            return;

        if (_configurationService.Configuration.IsDatabaseReadOnly(_databaseKey))
        {
            _messenger.Send(new StatusUpdateEvent(DatabaseMessages.ReadOnly, true));
            StatusText = DatabaseMessages.ReadOnly;
            return;
        }

        // Validate shortcut uniqueness if it has changed and is not empty
        if (!string.IsNullOrWhiteSpace(Shortcut))
        {
            var existingShortcut = await _shortcutService.GetByClipIdAsync(_databaseKey, _originalClip.Id);
            var shortcutChanged = existingShortcut?.Nickname != Shortcut;

            if (shortcutChanged)
            {
                // Check if this shortcut is already used by another clip
                var allShortcuts = await _shortcutService.GetAllAsync(_databaseKey);
                var conflictingShortcut = allShortcuts.FirstOrDefault(p =>
                    p.Nickname.Equals(Shortcut, StringComparison.OrdinalIgnoreCase) &&
                    p.ClipId != _originalClip.Id);

                if (conflictingShortcut != null)
                {
                    StatusText = $"Error: Shortcut '{Shortcut}' is already used by another clip.";
                    return;
                }
            }
        }

        // Update the clip with edited values
        // A changed title is custom and no longer follows the clip's text. The title of an encrypted clip is stored encrypted,
        // so the readable one shown must not be saved if it wasn't changed
        var titleToSave = Title == _loadedTitle ? null : Title;
        if (titleToSave != null)
        {
            _originalClip.Title = titleToSave;
            _originalClip.CustomTitle |= _originalClip.Encrypted || !string.IsNullOrWhiteSpace(titleToSave);
        }

        _originalClip.SourceUrl = SourceUrl;
        _originalClip.SortKey = SortKey;
        _originalClip.Locale = Locale;
        _originalClip.Encrypted = Encrypted;
        _originalClip.Macro = Macro;
        _originalClip.LastModified = DateTimeOffset.Now;

        await _clipService.UpdateAsync(_databaseKey, _originalClip);

        // Update or delete the shortcut (null/empty shortcut deletes it)
        await _shortcutService.UpdateClipShortcutAsync(_databaseKey, _originalClip.Id, Shortcut, titleToSave);

        StatusText = "Status: Clip updated successfully.";
    }

    [RelayCommand]
    private void Cancel()
    {
        // Dialog will be closed by IsCancel binding
    }

    [RelayCommand]
    private void Help()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "https://jeremy.browns.info/ClipMate/user-interface/cliplist/",
            UseShellExecute = true,
        });
    }

    /// <summary>
    /// Gets the appropriate icon for a clipboard format.
    /// </summary>
    private static string GetIconForFormat(string formatName, int formatCode)
    {
        // Text formats
        if (formatCode == Formats.Text.Code || formatCode == Formats.UnicodeText.Code ||
            formatName == Formats.Text.Name || formatName == Formats.UnicodeText.Name)
            return "📄"; // Document

        // RTF format
        if (formatName == "CF_RTF" || formatCode == Formats.RichText.Code)
            return "🅰"; // Letter A (formatted)

        // HTML format
        if (formatName == Formats.Html.Name || formatCode == Formats.Html.Code || formatCode == Formats.HtmlAlt.Code)
            return "🌐"; // Globe (web)

        // Image formats
        if (formatCode == Formats.Bitmap.Code || formatCode == Formats.Dib.Code ||
            formatName == Formats.Bitmap.Name || formatName == Formats.Dib.Name || formatName == Formats.EnhMetafile.Name)
            return "🖼"; // Picture frame

        // File list format
        if (formatCode == Formats.HDrop.Code || formatName == Formats.HDrop.Name)
            return "📁"; // Folder

        // Unknown format
        return "❓";
    }
}
