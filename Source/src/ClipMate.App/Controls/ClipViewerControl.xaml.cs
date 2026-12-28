using System.Buffers;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using ClipMate.App.Models;
using ClipMate.App.Services;
using ClipMate.App.ViewModels;
using ClipMate.App.Views.Dialogs;
using ClipMate.Core.Constants;
using ClipMate.Core.Events;
using ClipMate.Core.Helpers;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Models.Networking;
using ClipMate.Core.Repositories;
using ClipMate.Core.Services;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Core.ValueObjects;
using ClipMate.Data;
using ClipMate.Platform.Helpers;
using CommunityToolkit.Mvvm.Messaging;
using DevExpress.Xpf.Bars;
using DevExpress.XtraRichEdit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ThrottleDebounce;
using Application = System.Windows.Application;
using Binding = System.Windows.Data.Binding;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;
using PrintPreviewDialog = ClipMate.App.Views.Dialogs.PrintPreviewDialog;

namespace ClipMate.App.Controls;

/// <summary>
/// Multi-tab viewer for clipboard data with support for Text, HTML, RTF, Markdown, Bitmap, Picture, and Binary formats.
/// Listens to ClipSelectedEvent, PreferencesChangedEvent, and ClipCacheExpiredMessage via MVVM Toolkit Messenger.
/// </summary>
public partial class ClipViewerControl : IRecipient<ClipSelectedEvent>, IRecipient<PreferencesChangedEvent>, IRecipient<ClipCacheExpiredMessage>,
    IRecipient<PowerPasteFragmentChangedEvent>, IRecipient<CheckSpellingRequestedEvent>,
    IRecipient<UndoTextChangeRequestedEvent>, IRecipient<SaveClipEditsRequest>,
    IRecipient<SearchWordsChangedEvent>
{
    #region Constructor

    public ClipViewerControl()
    {
        InitializeComponent();

        // Get services from DI container
        var app = (App)Application.Current;
        var serviceProvider = app.ServiceProvider;

        _logger = serviceProvider.GetRequiredService<ILogger<ClipViewerControl>>();
        _messenger = serviceProvider.GetRequiredService<IMessenger>();
        _configurationService = serviceProvider.GetRequiredService<IConfigurationService>();
        _textTransformService = serviceProvider.GetRequiredService<TextTransformService>();
        _databaseContextFactory = serviceProvider.GetRequiredService<IDatabaseContextFactory>();
        _clipService = serviceProvider.GetRequiredService<IClipService>();
        _collectionService = serviceProvider.GetRequiredService<ICollectionService>();
        _currentClipWriter = serviceProvider.GetRequiredService<ICurrentClipWriter>();
        _undoService = serviceProvider.GetRequiredService<IUndoService>();
        _blobCacheService = serviceProvider.GetRequiredService<IDecryptedBlobCacheService>();
        _databases = serviceProvider.GetRequiredService<IDatabases>();
        _searchResultsCache = serviceProvider.GetRequiredService<SearchResultsCache>();

        _pendingEdits = new PendingClipEdits(SaveEditAsync);

        // Initialize toolbar ViewModel
        _toolbarViewModel = serviceProvider.GetRequiredService<ClipViewerToolbarViewModel>();
        TextEditorToolbar.DataContext = _toolbarViewModel;

        // The Bitmap and Picture tabs' Tack is the Text tab's, as in ClipMate 7, where they share one action
        var tackBinding = new Binding(nameof(ClipViewerToolbarViewModel.IsTacked)) { Source = _toolbarViewModel, Mode = BindingMode.TwoWay };
        BitmapViewer.SetBinding(ImageViewerControl.IsTackedProperty, tackBinding);
        PictureViewer.SetBinding(ImageViewerControl.IsTackedProperty, tackBinding);

        // Wire up toolbar command handlers
        WireToolbarCommands();

        // Load Monaco Editor configuration
        var monacoOptions = _configurationService.Configuration.MonacoEditor;
        _logger.LogInformation("Monaco configuration loaded - EnableDebug: {EnableDebug}, Theme: {Theme}, FontSize: {FontSize}",
            monacoOptions.EnableDebug, monacoOptions.Theme, monacoOptions.FontSize);

        TextEditor.EditorOptions = monacoOptions;

        // Register for ClipSelectedEvent and PreferencesChangedEvent messages
        Loaded += (_, _) =>
        {
            _messenger.Register<ClipSelectedEvent>(this);
            _messenger.Register<PreferencesChangedEvent>(this);
            _messenger.Register<ClipCacheExpiredMessage>(this);
            _messenger.Register<PowerPasteFragmentChangedEvent>(this);
            _messenger.Register<CheckSpellingRequestedEvent>(this);
            _messenger.Register<UndoTextChangeRequestedEvent>(this);
            _messenger.Register<SaveClipEditsRequest>(this);
            _messenger.Register<SearchWordsChangedEvent>(this);

            // Apply initial editor settings
            ApplyEditorSettings();

            // Set up debounced auto-save (1 second after last change)
            // Wrapped as a Func because ThrottleDebounce 3.0.0's Action overloads throw RuntimeBinderException on execution
            _debouncedTextSave = Debouncer.Debounce(() =>
            {
                Dispatcher.InvokeAsync(() => _pendingEdits.SaveAsync(true));
                return true;
            }, TimeSpan.FromSeconds(1));

            // Monitor Text property changes on text editor
            var textDescriptor = DependencyPropertyDescriptor.FromProperty(MonacoEditorControl.TextProperty, typeof(MonacoEditorControl));
            textDescriptor?.AddValueChanged(TextEditor, OnTextEditorTextChanged);

            // Monitor Language property changes on text editor
            var textLangDescriptor = DependencyPropertyDescriptor.FromProperty(MonacoEditorControl.LanguageProperty, typeof(MonacoEditorControl));
            textLangDescriptor?.AddValueChanged(TextEditor, OnTextEditorLanguageChanged);

            // Monitor Monaco initialization to sync available languages
            var isInitDescriptor = DependencyPropertyDescriptor.FromProperty(MonacoEditorControl.IsInitializedProperty, typeof(MonacoEditorControl));
            isInitDescriptor?.AddValueChanged(TextEditor, OnMonacoInitialized);
        };

        // Hidden, minimized to the tray or on another tab: the edited clip is what the user pastes next
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false)
                _ = SavePendingEditsAsync(true);
        };

        Unloaded += (_, _) =>
        {
            _messenger.Unregister<ClipSelectedEvent>(this);
            _messenger.Unregister<PreferencesChangedEvent>(this);
            _messenger.Unregister<ClipCacheExpiredMessage>(this);
            _messenger.Unregister<PowerPasteFragmentChangedEvent>(this);
            _messenger.Unregister<CheckSpellingRequestedEvent>(this);
            _messenger.Unregister<UndoTextChangeRequestedEvent>(this);
            _messenger.Unregister<SaveClipEditsRequest>(this);
            _messenger.Unregister<SearchWordsChangedEvent>(this);

            _ = SavePendingEditsAsync(false);

            // Cancel any ongoing load operation
            _loadCancellationTokenSource?.Cancel();
            _loadCancellationTokenSource?.Dispose();
            _loadCancellationTokenSource = null;

            // Remove value change handlers
            var textDescriptor = DependencyPropertyDescriptor.FromProperty(MonacoEditorControl.TextProperty, typeof(MonacoEditorControl));
            textDescriptor?.RemoveValueChanged(TextEditor, OnTextEditorTextChanged);

            var textLangDescriptor = DependencyPropertyDescriptor.FromProperty(MonacoEditorControl.LanguageProperty, typeof(MonacoEditorControl));
            textLangDescriptor?.RemoveValueChanged(TextEditor, OnTextEditorLanguageChanged);

            var isInitDescriptor = DependencyPropertyDescriptor.FromProperty(MonacoEditorControl.IsInitializedProperty, typeof(MonacoEditorControl));
            isInitDescriptor?.RemoveValueChanged(TextEditor, OnMonacoInitialized);
        };
    }

    #endregion

    #region Property Changed Handlers

    private static async void OnClipIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ClipViewerControl control)
            return;

        control._requestedClipId = e.NewValue as Guid?;
        if (e.NewValue is Guid clipId)
        {
            // When ClipId is set directly (not via event), we don't have database key
            // Fall back to current or default database
            var token = control._loadCancellationTokenSource?.Token ?? CancellationToken.None;

            try
            {
                await control.LoadClipDataAsync(clipId, control._currentDatabaseKey, token);
            }
            catch (OperationCanceledException)
            {
                // Cancellation is expected when user rapidly switches clips - don't log
            }
        }
        else
        {
            // No clip selected - hide all tabs
            control.HideAllTabs();
        }
    }

    #endregion

    #region Event Handlers

    private void OnBinaryFormatChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BinaryFormatComboBox.SelectedItem is string formatName &&
            _binaryFormats.TryGetValue(formatName, out var data))
            HexViewer.Stream = new MemoryStream(data);
    }

    #endregion

    #region Messenger Event Handlers

    /// <summary>
    /// Receives ClipSelectedEvent messages from the messenger.
    /// </summary>
    public void Receive(ClipSelectedEvent message)
    {
        var clipId = message.SelectedClip?.Id;
        var databaseKey = message.DatabaseKey;
        _logger.LogInformation("[ClipViewer] Received ClipSelectedEvent - ClipId: {ClipId}, DatabaseKey: {DatabaseKey}, IsTacked: {IsTacked}", clipId, databaseKey, _toolbarViewModel.IsTacked);

        // If tacked, ignore the selection of another clip (keep viewer pinned to current clip)
        if (_toolbarViewModel.IsTacked && clipId != ClipId)
        {
            _logger.LogDebug("[ClipViewer] Ignoring ClipSelectedEvent because viewer is tacked");
            return;
        }

        if (clipId.HasValue)
            _requestedClipId = clipId;

        // Cancel previous load operation
        _loadCancellationTokenSource?.Cancel();
        _loadCancellationTokenSource?.Dispose();
        _loadCancellationTokenSource = new CancellationTokenSource();

        // Store the database key before loading
        if (!string.IsNullOrEmpty(databaseKey))
            _currentDatabaseKey = databaseKey;

        // Force reload even if ClipId hasn't changed (e.g., after temporary decryption)
        if (clipId.HasValue)
            _ = LoadClipDataAsync(clipId.Value, _currentDatabaseKey, _loadCancellationTokenSource.Token);
    }

    /// <summary>
    /// Receives PreferencesChangedEvent messages from the messenger.
    /// </summary>
    public void Receive(PreferencesChangedEvent message)
    {
        _logger.LogInformation("[ClipViewer] Received PreferencesChangedEvent - Applying editor settings");
        ApplyEditorSettings();
    }

    /// <summary>
    /// Receives ClipCacheExpiredMessage when a temporarily decrypted clip's cache expires.
    /// Reloads the clip to show encrypted placeholder instead of cached decrypted data.
    /// </summary>
    public void Receive(ClipCacheExpiredMessage message)
    {
        // Marshal to UI thread since cache expiration happens on background thread
        Dispatcher.Invoke(() =>
        {
            // If we're currently viewing this clip, reload to show encrypted state
            if (ClipId != message.ClipId)
                return;

            _logger.LogInformation("[ClipViewer] Cache expired for currently viewed clip - reloading");

            // Cancel any in-progress load and reload
            _loadCancellationTokenSource?.Cancel();
            _loadCancellationTokenSource?.Dispose();
            _loadCancellationTokenSource = new CancellationTokenSource();

            _ = LoadClipDataAsync(message.ClipId, _currentDatabaseKey, _loadCancellationTokenSource.Token);
        });
    }

    /// <summary>
    /// Shows the Fragment Power Paste will paste next selected in the clip's text, as ClipMate 7's editor does. When its
    /// clip is still loading, the Fragment is selected once the text is in.
    /// </summary>
    /// <summary>
    /// Edit > Check Spelling (F7): the editor in the active window checks its clip, if it shows text.
    /// </summary>
    public void Receive(CheckSpellingRequestedEvent message)
    {
        if (message.Handled || !IsVisible || TextTab.Visibility != Visibility.Visible || Window.GetWindow(this)?.IsActive != true)
            return;

        message.Handled = true;
        EditText(HandleCheckSpellingAsync);
    }

    /// <summary>
    /// Edit > Undo: an edit of the clip being undone that isn't saved yet is part of what is undone, so it must not be saved
    /// over the restored text before that is shown.
    /// </summary>
    public void Receive(UndoTextChangeRequestedEvent message)
    {
        if (ClipId is { } clipId && _undoService.LastChange?.Includes(_currentDatabaseKey, clipId) == true)
            _pendingEdits.Discard(clipId);
    }

    /// <summary>
    /// Saves the edits not saved yet, before something else changes or locks their clips.
    /// </summary>
    public void Receive(SaveClipEditsRequest message) => message.Add(SavePendingEditsAsync(false));

    /// <summary>
    /// Highlights what was searched for in the text shown, or stops. A clip still loading does so once its text is in.
    /// </summary>
    public void Receive(SearchWordsChangedEvent message) => Dispatcher.Invoke(() =>
    {
        if (!IsLoading)
            _ = HighlightSearchWordsAsync(false);
    });

    public void Receive(PowerPasteFragmentChangedEvent message)
    {
        Dispatcher.Invoke(() =>
        {
            var previous = _fragment;
            _fragment = message.ClipId == null ? null : message;

            if (_fragment != null)
            {
                if (ClipId == _fragment.ClipId && !IsLoading)
                    _ = ShowFragmentAsync();
            }
            else if (previous != null && ClipId == previous.ClipId && !IsLoading)
                _ = TextEditor.SelectRangeAsync(0, 0);
        });
    }

    #endregion

    #region Dependency Properties

    public static readonly DependencyProperty ClipIdProperty =
        DependencyProperty.Register(
            nameof(ClipId),
            typeof(Guid?),
            typeof(ClipViewerControl),
            new PropertyMetadata(null, OnClipIdChanged));

    public static readonly DependencyProperty IsLoadingProperty =
        DependencyProperty.Register(
            nameof(IsLoading),
            typeof(bool),
            typeof(ClipViewerControl),
            new PropertyMetadata(false));

    public Guid? ClipId
    {
        get => (Guid?)GetValue(ClipIdProperty);
        set => SetValue(ClipIdProperty, value);
    }

    public bool IsLoading
    {
        get => (bool)GetValue(IsLoadingProperty);
        private set => SetValue(IsLoadingProperty, value);
    }

    /// <summary>
    /// Gets whether the viewer is tacked (pinned to current clip).
    /// </summary>
    public bool IsTacked => _toolbarViewModel?.IsTacked ?? false;

    /// <summary>
    /// Gets or sets whether the text editor shows its toolbar.
    /// </summary>
    public bool ShowsEditorToolbar
    {
        get => TextEditorToolbar.Visibility == Visibility.Visible;
        set => TextEditorToolbar.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    #endregion

    #region Fields

    private readonly ILogger<ClipViewerControl> _logger;
    private readonly IMessenger _messenger;
    private readonly IConfigurationService _configurationService;
    private readonly ClipViewerToolbarViewModel _toolbarViewModel;
    private readonly TextTransformService _textTransformService;
    private readonly IDatabaseContextFactory _databaseContextFactory;
    private readonly IClipService _clipService;
    private readonly ICollectionService _collectionService;
    private readonly ICurrentClipWriter _currentClipWriter;
    private readonly SearchResultsCache _searchResultsCache;
    private readonly IDecryptedBlobCacheService _blobCacheService;
    private readonly IDatabases _databases;
    private readonly IUndoService _undoService;
    private readonly SemaphoreSlim _loadSemaphore = new(1, 1);

    private CancellationTokenSource? _loadCancellationTokenSource;
    private Clip? _currentClip;
    private List<ClipData> _currentClipData = [];
    private Dictionary<Guid, BlobTxt> _textBlobs = [];
    private Dictionary<Guid, BlobJpg> _jpgBlobs = [];
    private Dictionary<Guid, BlobPng> _pngBlobs = [];
    private Dictionary<Guid, BlobBlob> _binaryBlobs = [];
    private readonly Dictionary<string, byte[]> _binaryFormats = [];

    // Raw HTML/RTF of the current clip, used as the source for the Markdown tab
    private string? _currentRawHtml;
    private string? _currentRawRtf;

    // The Fragment Power Paste will paste next, while one is waiting
    private PowerPasteFragmentChangedEvent? _fragment;

    // Track which ClipData entries are being edited
    private Guid? _textFormatClipDataId;

    // Track when we're loading content (not editing)
    private bool _isLoadingContent;

    // Track what changed to optimize saves
    private readonly PendingClipEdits _pendingEdits;

    // Another clip, or exiting, waits for the save, so an editor that doesn't answer can't hold it up
    private static readonly TimeSpan _editorTimeout = TimeSpan.FromSeconds(2);

    // The Database of the text shown; _currentDatabaseKey already names the next clip's while that one loads
    private string? _textFormatDatabaseKey;

    // The clip last asked for, which can still be loading
    private Guid? _requestedClipId;

    // Debounced actions for auto-save
    private RateLimitedFunc<bool>? _debouncedTextSave;

    #endregion

    #region Data Loading

    private string? _currentDatabaseKey;

    private async Task LoadClipDataAsync(Guid clipId, string? databaseKey, CancellationToken cancellationToken = default)
    {
        // Wait for any previous load operation to complete to prevent concurrent DbContext access
        await _loadSemaphore.WaitAsync(cancellationToken);
        try
        {
            // The edits so far belong to the clip shown until now
            await SavePendingEditsAsync(false);
            cancellationToken.ThrowIfCancellationRequested();

            IsLoading = true;
            _isLoadingContent = true; // Suppress save operations during load

            // Store the clip ID and database key for this clip
            ClipId = clipId;
            _currentDatabaseKey = databaseKey;

            _logger.LogInformation("[ClipViewer] LoadClipDataAsync START - ClipId: {ClipId}", clipId);

            await LoadClipDataInternalAsync(clipId, cancellationToken);
        }
        finally
        {
            _loadSemaphore.Release();
            IsLoading = false;
            _isLoadingContent = false; // Re-enable save operations
        }
    }

    private async Task LoadClipDataInternalAsync(Guid clipId, CancellationToken cancellationToken)
    {
        try
        {
            // Get database context for the clip's database
            if (string.IsNullOrEmpty(_currentDatabaseKey))
            {
                _logger.LogWarning("No database key provided for clip {ClipId}, using default database", clipId);
                _currentDatabaseKey = _configurationService.Configuration.DefaultDatabase;
            }

            if (string.IsNullOrEmpty(_currentDatabaseKey))
                throw new InvalidOperationException("No database configured");

            // Read the clip, its formats and their content from its Database. A Remote Database is read from its
            // Peer (large content arrives in chunks) and is read-only, so it has no saved editor state.
            var database = _databases.Get(_currentDatabaseKey);
            var monacoStateRepository = database.IsReadOnly ? null : _databaseContextFactory.GetMonacoEditorStateRepository(_currentDatabaseKey);
            var content = await database.GetClipContentAsync(clipId, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            // The Clip object tells whether the content is encrypted
            _currentClip = content?.Clip;

            // All ClipData entries for this clip
            _currentClipData = (content?.Formats ?? [])
                .OrderBy(p => p.FormatName)
                .ToList();

            _logger.LogInformation("[ClipViewer] Found {Count} ClipData entries", _currentClipData.Count);

            if (_currentClipData.Count == 0)
            {
                _logger.LogWarning("No ClipData entries found for ClipId: {ClipId}", clipId);
                HideAllTabs();
                return;
            }

            // Load all BLOBs - check cache first, fallback to database
            var cachedBlobs = _blobCacheService.GetDecryptedBlobs(clipId);

            if (cachedBlobs != null)
            {
                // Use cached decrypted BLOBs
                _logger.LogInformation("[ClipViewer] Using cached decrypted BLOBs for clip {ClipId}", clipId);
                _textBlobs = cachedBlobs.TextBlobs.ToDictionary(p => p.ClipDataId);
                _jpgBlobs = cachedBlobs.JpgBlobs.ToDictionary(p => p.ClipDataId);
                _pngBlobs = cachedBlobs.PngBlobs.ToDictionary(p => p.ClipDataId);
                _binaryBlobs = cachedBlobs.BinaryBlobs.ToDictionary(p => p.ClipDataId);

                // Log details of cached text blobs for debugging
                foreach (var textBlob in cachedBlobs.TextBlobs)
                {
                    _logger.LogDebug("[ClipViewer] Cached TextBlob: ClipDataId={ClipDataId}, Data length={Length}",
                        textBlob.ClipDataId, textBlob.Data.Length);
                }
            }
            else if (_currentClip?.Encrypted == true)
            {
                // Clip is encrypted but not in cache - show encrypted message
                _logger.LogInformation("[ClipViewer] Clip {ClipId} is encrypted with no cached data - showing placeholder", clipId);

                // Create empty dictionaries
                _textBlobs = new Dictionary<Guid, BlobTxt>();
                _jpgBlobs = new Dictionary<Guid, BlobJpg>();
                _pngBlobs = new Dictionary<Guid, BlobPng>();
                _binaryBlobs = new Dictionary<Guid, BlobBlob>();

                // Show encrypted message
                HideAllTabs();
                await ShowEncryptedPlaceholderAsync();
                return;
            }
            else
            {
                // Stored content (not encrypted), already read above
                _logger.LogInformation("[ClipViewer] Using stored BLOBs for clip {ClipId}", clipId);

                // Create lookup dictionaries by ClipDataId
                _textBlobs = content!.TextBlobs.ToDictionary(p => p.ClipDataId);
                _jpgBlobs = content.JpgBlobs.ToDictionary(p => p.ClipDataId);
                _pngBlobs = content.PngBlobs.ToDictionary(p => p.ClipDataId);
                _binaryBlobs = content.BinaryBlobs.ToDictionary(p => p.ClipDataId);
            }

            _logger.LogInformation("[ClipViewer] Loaded blobs - Text: {TextCount}, JPG: {JpgCount}, PNG: {PngCount}, Binary: {BinaryCount}",
                _textBlobs.Count, _jpgBlobs.Count, _pngBlobs.Count, _binaryBlobs.Count);

            // Reset all tabs
            ResetAllTabs();

            // Load data for each format type
            _logger.LogInformation("[ClipViewer] Loading formats for ClipId: {ClipId}", clipId);
            await LoadTextFormatsAsync(monacoStateRepository, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogDebug("[ClipViewer] Loaded text formats");
            await LoadHtmlFormatAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogDebug("[ClipViewer] Loaded HTML format");
            await LoadRtfFormatAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogDebug("[ClipViewer] Loaded RTF format");
            LoadMarkdownFormat();
            _logger.LogDebug("[ClipViewer] Loaded Markdown format");
            await LoadBitmapFormatsAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogDebug("[ClipViewer] Loaded bitmap formats");
            await LoadPictureFormatsAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogDebug("[ClipViewer] Loaded picture formats");
            await LoadBinaryFormatsAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogDebug("[ClipViewer] Loaded binary formats");
            _logger.LogInformation("[ClipViewer] All formats loaded for ClipId: {ClipId}", clipId);

            // Select default tab based on preferences
            SetDefaultActiveTab();
            _logger.LogInformation("[ClipViewer] Default tab selected and load complete for ClipId: {ClipId}", clipId);
        }
        catch (OperationCanceledException)
        {
            _logger.LogDebug("Load clip data cancelled for ClipId: {ClipId}", clipId);
        }
        catch (DatabaseUnavailableException ex)
        {
            // An offline or slow Peer: say so without a modal error on every selection
            _logger.LogInformation("Could not load remote clip {ClipId}: {Reason}", clipId, ex.Message);
            HideAllTabs();
            _messenger.Send(new StatusUpdateEvent(ex.Message, true));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading clip data for ClipId: {ClipId}", clipId);
            MessageBox.Show($"Error loading clip data: {ex.Message}", "Load Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Selects the waiting Fragment when the text shown is its clip's.
    /// </summary>
    private async Task ShowFragmentAsync()
    {
        if (_fragment is { } fragment && ClipId == fragment.ClipId)
            await TextEditor.SelectRangeAsync(fragment.Start, fragment.Length);
    }

    /// <summary>
    /// Highlights the words of the search whose results are shown, never in the message shown in place of a locked clip.
    /// </summary>
    /// <param name="reveal">Whether to scroll to the first of them.</param>
    private async Task HighlightSearchWordsAsync(bool reveal)
    {
        var isLocked = _currentClip is { Encrypted: true } clip && _blobCacheService.GetDecryptedBlobs(clip.Id) == null;
        await TextEditor.HighlightWordsAsync(isLocked ? [] : _searchResultsCache.ShownWords, reveal);
    }

    private async Task LoadTextFormatsAsync(IMonacoEditorStateRepository? monacoStateRepository, CancellationToken cancellationToken = default)
    {
        // Debug log all ClipData entries
        foreach (var item in _currentClipData)
        {
            _logger.LogDebug("[ClipViewer] ClipData: Format={Format}/{FormatName}, StorageType={StorageType}, Id={Id}, HasBlob={HasBlob}",
                item.Format, item.FormatName, item.StorageType, item.Id, _textBlobs.ContainsKey(item.Id));
        }

        // Look for text formats (CF_TEXT or CF_UNICODETEXT)
        ClipData? textFormat = null;
        foreach (var item in _currentClipData)
        {
            if (item.StorageType != StorageType.Text ||
                item.Format != Formats.Text.Code && item.Format != Formats.UnicodeText.Code)
                continue;

            textFormat = item;
            break;
        }

        _logger.LogDebug("[ClipViewer] Text format search result: {Result}, Looking for formats {Text}/{Unicode}",
            textFormat != null
                ? $"Found {textFormat.FormatName}"
                : "Not found",
            Formats.Text.Code, Formats.UnicodeText.Code);

        if (textFormat != null && _textBlobs.TryGetValue(textFormat.Id, out var blobData))
        {
            // Check if clip is encrypted and data is not from cache (i.e., Base64 from database)
            var isEncryptedAndNotCached = _currentClip?.Encrypted == true &&
                                          _blobCacheService.GetDecryptedBlobs(_currentClip.Id) == null;

            if (isEncryptedAndNotCached)
            {
                // Show encrypted placeholder message instead of Base64
                _logger.LogInformation("[ClipViewer] Clip is encrypted and cache expired - showing placeholder");

                await WaitForMonacoInitializationAsync(TextEditor, 10000, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                await TextEditor.LoadContentAsync(
                    "🔒 This clip is encrypted\n\nEnter the passphrase to view the content.",
                    "plaintext");

                TextEditor.IsReadOnly = true; // Read-only for encrypted placeholder
                TextEditor.Visibility = Visibility.Visible;
                NoTextMessage.Visibility = Visibility.Collapsed;
                TextTab.Visibility = Visibility.Visible;

                _textFormatClipDataId = null; // Don't allow saving encrypted placeholder
                return;
            }

            // Wait for Monaco to initialize before setting text
            await WaitForMonacoInitializationAsync(TextEditor, 10000, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            // Load saved language and view state from MonacoEditorState
            var editorState = monacoStateRepository == null
                ? null
                : await monacoStateRepository.GetByClipDataIdAsync(textFormat.Id, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var savedLanguage = editorState?.Language ?? "plaintext";

            // Load everything in one atomic operation
            await TextEditor.LoadContentAsync(blobData.Data, savedLanguage, editorState?.ViewState);

            // The clips of a read-only Database or collection can be viewed and copied, never edited
            var isReadOnly = IsReadOnlyDatabase() || await IsInReadOnlyCollectionAsync(_currentClip?.CollectionId);
            cancellationToken.ThrowIfCancellationRequested();
            TextEditor.IsReadOnly = isReadOnly;
            TextEditor.Visibility = Visibility.Visible;
            NoTextMessage.Visibility = Visibility.Collapsed;
            TextTab.Visibility = Visibility.Visible;

            // Track the ClipData ID for saving changes (never for a clip that can't be edited)
            _textFormatClipDataId = isReadOnly ? null : textFormat.Id;
            _textFormatDatabaseKey = _currentDatabaseKey;

            await HighlightSearchWordsAsync(true);
            await ShowFragmentAsync();
            return;
        }

        // No text format available
        TextEditor.Visibility = Visibility.Collapsed;
        NoTextMessage.Visibility = Visibility.Visible;
        TextTab.Visibility = Visibility.Collapsed;
    }

    // ReSharper disable once UnusedParameter.Local
    private Task LoadHtmlFormatAsync(CancellationToken cancellationToken = default)
    {
        var htmlFormat = _currentClipData
            .FirstOrDefault(p =>
                (p.Format == Formats.Html.Code || p.Format == Formats.HtmlAlt.Code) && p.StorageType == StorageType.Text);

        _logger.LogDebug("[ClipViewer] HTML format search result: {Result}, Looking for formats {Html}/{HtmlAlt}",
            htmlFormat != null
                ? $"Found {htmlFormat.FormatName}"
                : "Not found",
            Formats.Html.Code, Formats.HtmlAlt.Code);

        if (htmlFormat != null)
        {
            var hasBlob = _textBlobs.ContainsKey(htmlFormat.Id);
            _logger.LogDebug("[ClipViewer] HTML format has blob: {HasBlob}, BlobData length: {Length}",
                hasBlob, hasBlob
                    ? _textBlobs[htmlFormat.Id].Data.Length
                    : 0);
        }

        if (htmlFormat != null && _textBlobs.TryGetValue(htmlFormat.Id, out var blobData))
        {
            // Check if clip is encrypted and data is not from cache
            var isEncryptedAndNotCached = _currentClip?.Encrypted == true &&
                                          _blobCacheService.GetDecryptedBlobs(_currentClip.Id) == null;

            if (isEncryptedAndNotCached)
            {
                // Hide HTML tab for encrypted clips without cache
                _logger.LogInformation("[ClipViewer] HTML clip is encrypted and cache expired - hiding tab");
                HtmlTab.Visibility = Visibility.Collapsed;
                return Task.CompletedTask;
            }

            try
            {
                _logger.LogDebug("[ClipViewer] Starting HTML format load");

                _currentRawHtml = blobData.Data;

                // Make tab visible so content can be displayed
                HtmlTab.Visibility = Visibility.Visible;
                NoHtmlMessage.Visibility = Visibility.Collapsed;
                HtmlPreview.Visibility = Visibility.Visible;

                // Load HTML viewer options from configuration
                var config = _configurationService.Configuration;
                HtmlUseAllHtmlInClipCheckItem.IsChecked = config.Preferences.HtmlUseAllHtmlInClip;
                HtmlDeleteScriptsCheckItem.IsChecked = config.Preferences.HtmlDeleteScripts;

                // Parse CF_HTML format to extract actual HTML content
                var htmlContent = config.Preferences.HtmlUseAllHtmlInClip
                    ? blobData.Data
                    : CfHtmlParser.ParseCfHtmlFormat(blobData.Data);

                // The clip's Source URL, as in the clip list and Clip Properties; a clip without one may still have it in its header
                var sourceUrl = string.IsNullOrWhiteSpace(_currentClip?.SourceUrl)
                    ? CfHtmlParser.ExtractSourceUrl(blobData.Data)
                    : _currentClip.SourceUrl;

                HtmlSourceUrlEdit.EditValue = sourceUrl ?? "(No source URL found)";

                // Strip scripts if DeleteScripts option is enabled
                if (config.Preferences.HtmlDeleteScripts)
                    htmlContent = CfHtmlParser.StripScripts(htmlContent);

                // Display HTML content using HtmlRenderer.WPF (handles DPI automatically)
                _logger.LogDebug("[ClipViewer] Rendering HTML content with HtmlRenderer.WPF");
                HtmlPreview.Text = htmlContent;

                _logger.LogInformation("[ClipViewer] HTML tab displayed successfully");

                return Task.CompletedTask;
            }
            catch (OperationCanceledException)
            {
                _logger.LogDebug("[ClipViewer] HTML format load cancelled");
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[ClipViewer] Error loading HTML format");
                // Fall through to hide HTML tab
            }
        }

        // No HTML format available
        HtmlPreview.Visibility = Visibility.Collapsed;
        NoHtmlMessage.Visibility = Visibility.Visible;
        HtmlTab.Visibility = Visibility.Collapsed;
        _logger.LogDebug("[ClipViewer] No HTML format available");
        return Task.CompletedTask;
    }

    /// <summary>
    /// Handler for HTML Navigate button click
    /// </summary>
    private async void OnHtmlPrintClick(object sender, ItemClickEventArgs e)
    {
        if (_currentClip == null || string.IsNullOrEmpty(HtmlPreview.Text))
        {
            _logger.LogDebug("[ClipViewer] Print from the HTML view skipped: no HTML shown");
            return;
        }

        try
        {
            var serviceProvider = ((App)Application.Current).ServiceProvider;
            var clip = new PrintClipData
            {
                ClipId = _currentClip.Id,
                Title = _currentClip.Title,
                Creator = _currentClip.Creator,
                Created = _currentClip.CapturedAt.DateTime,
                Url = HtmlSourceUrlEdit.EditValue as string ?? _currentClip.SourceUrl,
                Content = HtmlPreview.Text,
            };

            var dialog = serviceProvider.GetRequiredService<PrintPreviewDialog>();
            await dialog.SetHtml(clip, _configurationService.Configuration.Print);
            dialog.Owner = serviceProvider.GetRequiredService<IActiveWindowService>().DialogOwner;
            dialog.ShowDialog();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ClipViewer] Error printing the HTML view");
            MessageBox.Show($"Failed to print: {ex.Message}", "Print Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnHtmlNavigateClick(object sender, ItemClickEventArgs e)
    {
        if (HtmlSourceUrlEdit?.EditValue is not string url || string.IsNullOrWhiteSpace(url))
            return;

        try
        {
            // Ensure URL has a scheme
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                url = "http://" + url;

            // Open URL in default browser (HtmlRenderer doesn't support navigation)
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });

            _logger.LogInformation("[ClipViewer] Opened URL in default browser: {Url}", url);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ClipViewer] Error navigating to URL: {Url}", url);
            MessageBox.Show($"Invalid URL: {ex.Message}", "Navigation Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Saves the Scale / Scroll / Stretch choice made on the Bitmap or Picture tab, and shows the other tab the same way.
    /// </summary>
    private void OnImageViewModeChanged(object? sender, EventArgs e)
    {
        if (sender is not ImageViewerControl viewer)
            return;

        var mode = viewer.Mode;
        BitmapViewer.Mode = mode;
        PictureViewer.Mode = mode;

        _configurationService.Configuration.Preferences.ImageViewMode = mode;
        _ = _configurationService.SaveAsync();
        _logger.LogInformation("[ClipViewer] Image view mode set to {Mode}", mode);
    }

    /// <summary>
    /// Handler for HTML viewer option checkbox changes
    /// </summary>
    private void OnHtmlOptionChanged(object sender, ItemClickEventArgs e)
    {
        if (_isLoadingContent)
            return; // Ignore changes during initial load

        var config = _configurationService.Configuration;

        // Update configuration from checkboxes
        config.Preferences.HtmlUseAllHtmlInClip = HtmlUseAllHtmlInClipCheckItem?.IsChecked ?? false;
        config.Preferences.HtmlDeleteScripts = HtmlDeleteScriptsCheckItem?.IsChecked ?? true;

        // Save configuration asynchronously
        _ = _configurationService.SaveAsync();

        _logger.LogInformation("[ClipViewer] HTML options changed - UseAllHtml: {UseAllHtml}, DeleteScripts: {DeleteScripts}",
            config.Preferences.HtmlUseAllHtmlInClip,
            config.Preferences.HtmlDeleteScripts);

        // Reload current HTML content with new settings if we have clip data
        if (_currentClipData.Count > 0)
            _ = LoadHtmlFormatAsync();
    }

    // ReSharper disable once UnusedParameter.Local
    private Task LoadRtfFormatAsync(CancellationToken cancellationToken = default)
    {
        ClipData? rtfFormat = null;
        foreach (var item in _currentClipData)
        {
            if (!item.FormatName.Contains("RTF", StringComparison.OrdinalIgnoreCase) ||
                item.StorageType != StorageType.Text)
                continue;

            rtfFormat = item;
            break;
        }

        if (rtfFormat != null && _textBlobs.TryGetValue(rtfFormat.Id, out var blobData))
        {
            // Check if clip is encrypted and data is not from cache
            var isEncryptedAndNotCached = _currentClip?.Encrypted == true &&
                                          _blobCacheService.GetDecryptedBlobs(_currentClip.Id) == null;

            if (isEncryptedAndNotCached)
            {
                // Hide RTF tab for encrypted clips without cache
                _logger.LogInformation("[ClipViewer] RTF clip is encrypted and cache expired - hiding tab");
                RtfTab.Visibility = Visibility.Collapsed;
                return Task.CompletedTask;
            }

            _currentRawRtf = blobData.Data;

            try
            {
                // Load RTF content into DevExpress RichEditControl
                using var stream = new MemoryStream(Encoding.UTF8.GetBytes(blobData.Data));
                RtfViewer.Document.LoadDocument(stream, DocumentFormat.Rtf);

                RtfViewer.Visibility = Visibility.Visible;
                NoRtfMessage.Visibility = Visibility.Collapsed;
                RtfTab.Visibility = Visibility.Visible;
                return Task.CompletedTask;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error loading RTF format");
            }
        }

        // No RTF format available
        RtfViewer.Visibility = Visibility.Collapsed;
        NoRtfMessage.Visibility = Visibility.Visible;
        RtfTab.Visibility = Visibility.Collapsed;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Shows the Markdown tab when the clip has HTML or RTF content. Must run after the HTML and RTF loaders,
    /// which capture the raw content. Conversion itself is deferred until the tab is displayed.
    /// </summary>
    private void LoadMarkdownFormat()
    {
        MarkdownViewer.ViewModel.SetSource(_currentRawHtml, _currentRawRtf, _currentDatabaseKey,
            _currentClip?.CollectionId ?? Guid.Empty, _currentClip?.Title);

        var hasSource = MarkdownViewer.ViewModel.HasSource;
        MarkdownViewer.Visibility = hasSource ? Visibility.Visible : Visibility.Collapsed;
        NoMarkdownMessage.Visibility = hasSource ? Visibility.Collapsed : Visibility.Visible;
        MarkdownTab.Visibility = hasSource ? Visibility.Visible : Visibility.Collapsed;
    }

    // ReSharper disable once UnusedParameter.Local
    private Task LoadBitmapFormatsAsync(CancellationToken cancellationToken = default)
    {
        // Look for CF_BITMAP or CF_DIB formats (stored in BLOBBLOB)
        ClipData? bitmapFormat = null;
        foreach (var item in _currentClipData)
        {
            if (item.Format != Formats.Bitmap.Code && item.Format != Formats.Dib.Code ||
                item.StorageType != StorageType.Binary)
                continue;

            bitmapFormat = item;
            break;
        }

        if (bitmapFormat != null && _binaryBlobs.TryGetValue(bitmapFormat.Id, out var blobData))
        {
            try
            {
                var bitmap = BytesToBitmapImage(blobData.Data);
                BitmapViewer.Mode = _configurationService.Configuration.Preferences.ImageViewMode;
                BitmapViewer.Source = bitmap;
                BitmapViewer.Visibility = Visibility.Visible;
                NoBitmapMessage.Visibility = Visibility.Collapsed;
                BitmapTab.Visibility = Visibility.Visible;
                return Task.CompletedTask;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error loading bitmap format");
            }
        }

        // No bitmap format available
        BitmapViewer.Visibility = Visibility.Collapsed;
        NoBitmapMessage.Visibility = Visibility.Visible;
        BitmapTab.Visibility = Visibility.Collapsed;
        return Task.CompletedTask;
    }

    // ReSharper disable once UnusedParameter.Local
    private Task LoadPictureFormatsAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("[LoadPicture] Looking for PNG or JPG formats in {Count} ClipData entries", _currentClipData.Count);

        // Look for PNG or JPG formats
        ClipData? pngFormat = null;
        ClipData? jpgFormat = null;
        foreach (var item in _currentClipData)
        {
            if (pngFormat == null && item.StorageType == StorageType.Png)
                pngFormat = item;
            else if (jpgFormat == null && item.StorageType == StorageType.Jpeg)
                jpgFormat = item;

            if (pngFormat != null && jpgFormat != null)
                break;
        }

        _logger.LogDebug("[LoadPicture] PNG format found: {Found}, JPG format found: {Found2}",
            pngFormat != null, jpgFormat != null);

        byte[]? imageData = null;

        if (pngFormat != null && _pngBlobs.TryGetValue(pngFormat.Id, out var pngBlob))
        {
            imageData = pngBlob.Data;
            _logger.LogDebug("[LoadPicture] Retrieved PNG data: {Size} bytes", imageData.Length);
        }
        else if (jpgFormat != null && _jpgBlobs.TryGetValue(jpgFormat.Id, out var jpgBlob))
        {
            imageData = jpgBlob.Data;
            _logger.LogDebug("[LoadPicture] Retrieved JPG data: {Size} bytes", imageData.Length);
        }

        if (imageData != null)
        {
            try
            {
                _logger.LogDebug("[LoadPicture] Creating BitmapImage from {Size} bytes", imageData.Length);
                var bitmap = BytesToBitmapImage(imageData);
                _logger.LogDebug("[LoadPicture] BitmapImage created successfully: {Width}x{Height}",
                    bitmap.PixelWidth, bitmap.PixelHeight);

                PictureViewer.Mode = _configurationService.Configuration.Preferences.ImageViewMode;
                PictureViewer.Source = bitmap;
                PictureViewer.Visibility = Visibility.Visible;
                NoPictureMessage.Visibility = Visibility.Collapsed;
                PictureTab.Visibility = Visibility.Visible;

                // Force layout update
                PictureViewer.UpdateLayout();

                _logger.LogDebug("[LoadPicture] PictureViewer updated - Source set: {HasSource}, ActualWidth: {Width}, ActualHeight: {Height}, IsVisible: {IsVisible}",
                    PictureViewer.Source != null, PictureViewer.ActualWidth, PictureViewer.ActualHeight, PictureViewer.IsVisible);

                // Broadcast image dimensions for status bar
                if (ClipId.HasValue)
                    _messenger.Send(new ImageDimensionsLoadedEvent(ClipId.Value, bitmap.PixelWidth, bitmap.PixelHeight));

                return Task.CompletedTask;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error loading picture format");
            }
        }

        // No picture format available
        PictureViewer.Visibility = Visibility.Collapsed;
        NoPictureMessage.Visibility = Visibility.Visible;
        PictureTab.Visibility = Visibility.Collapsed;
        return Task.CompletedTask;
    }

    // ReSharper disable once UnusedParameter.Local
    private Task LoadBinaryFormatsAsync(CancellationToken cancellationToken = default)
    {
        _binaryFormats.Clear();
        BinaryFormatComboBox.Items.Clear();

        // Load all available formats into binary viewer
        foreach (var item in _currentClipData)
        {
            var data = item.StorageType switch
            {
                StorageType.Text when _textBlobs.TryGetValue(item.Id, out var txt) =>
                    Encoding.UTF8.GetBytes(txt.Data),
                StorageType.Jpeg when _jpgBlobs.TryGetValue(item.Id, out var jpg) =>
                    jpg.Data,
                StorageType.Png when _pngBlobs.TryGetValue(item.Id, out var png) =>
                    png.Data,
                StorageType.Binary when _binaryBlobs.TryGetValue(item.Id, out var blob) =>
                    blob.Data,
                var _ => null,
            };

            if (data is not { Length: > 0 })
                continue;

            var displayName = $"{item.FormatName} ({item.Format}) - {FormatBytes(item.Size)}";
            _binaryFormats[displayName] = data;
            BinaryFormatComboBox.Items.Add(displayName);
        }

        if (_binaryFormats.Count > 0)
        {
            BinaryFormatComboBox.SelectedIndex = 0;
            BinaryFormatComboBox.Visibility = Visibility.Visible;
            HexViewer.Visibility = Visibility.Visible;
            NoBinaryMessage.Visibility = Visibility.Collapsed;
            BinaryTab.Visibility = Visibility.Visible;
        }
        else
        {
            BinaryFormatComboBox.Visibility = Visibility.Collapsed;
            HexViewer.Visibility = Visibility.Collapsed;
            NoBinaryMessage.Visibility = Visibility.Visible;
            BinaryTab.Visibility = Visibility.Collapsed;
        }

        return Task.CompletedTask;
    }

    #endregion

    #region Editor Change Handlers

    private void OnTextEditorTextChanged(object? sender, EventArgs e)
    {
        // Don't save if we're loading content - only save actual user edits
        if (_isLoadingContent)
            return;

        if (CreateEdit() is not { } edit)
            return;

        // Undo is offered as soon as the user types; saving the edit adds what it did to the title
        if (_pendingEdits.LatestTextEdit == null && _currentClip != null)
            RecordTextChange(edit.DatabaseKey, _currentClip, edit.PreviousText, TextEditor.Text, null, null);

        _pendingEdits.Add(edit with { Text = TextEditor.Text });
        // Trigger debounced save
        _debouncedTextSave?.Invoke();
        _logger.LogDebug("[ClipViewer] Text editor text changed by user, save scheduled");
    }

    private void OnTextEditorLanguageChanged(object? sender, EventArgs e)
    {
        // Keep toolbar ViewModel in sync with editor language
        if (_toolbarViewModel.SelectedLanguage != TextEditor.Language)
            _toolbarViewModel.SelectedLanguage = TextEditor.Language;

        // Don't save if we're loading content - only save actual user changes
        if (_isLoadingContent)
            return;

        if (CreateEdit() is not { } edit)
            return;

        _pendingEdits.Add(edit with { Language = TextEditor.Language });
        // Save immediately when user changes language (no debounce)
        _ = _pendingEdits.SaveAsync(true);
        _logger.LogInformation("[ClipViewer] Text editor language changed by user to: {TextEditorLanguage}", TextEditor.Language);
    }

    private async void OnMonacoInitialized(object? sender, EventArgs e)
    {
        // Sync available languages from Monaco to toolbar ViewModel
        if (!TextEditor.IsInitialized)
            return;

        try
        {
            _toolbarViewModel.AvailableLanguages.Clear();

            // Copy languages from Monaco control to toolbar
            foreach (var item in TextEditor.AvailableLanguages)
                _toolbarViewModel.AvailableLanguages.Add(item);

            _logger.LogDebug("[ClipViewer] Synced {Count} languages from Monaco to toolbar", TextEditor.AvailableLanguages.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ClipViewer] Failed to sync languages from Monaco");
        }
    }

    #endregion

    #region Save Methods

    /// <summary>
    /// Whether the clip shown is in a Database nothing may be written to; a Database that can no longer be found
    /// counts as read-only, so nothing is saved to it.
    /// </summary>
    private bool IsReadOnlyDatabase() => IsReadOnlyDatabase(_currentDatabaseKey);

    private bool IsReadOnlyDatabase(string? databaseKey)
    {
        if (string.IsNullOrEmpty(databaseKey))
            return false;

        try
        {
            return _databases.Get(databaseKey).IsReadOnly;
        }
        catch (DatabaseUnavailableException)
        {
            return true;
        }
    }

    /// <summary>
    /// Whether a clip can't be edited because Read Only is set for its collection.
    /// </summary>
    private Task<bool> IsInReadOnlyCollectionAsync(Guid? collectionId) => IsInReadOnlyCollectionAsync(_currentDatabaseKey, collectionId);

    private async Task<bool> IsInReadOnlyCollectionAsync(string? databaseKey, Guid? collectionId) =>
        !string.IsNullOrEmpty(databaseKey) && !IsReadOnlyDatabase(databaseKey) &&
        await _collectionService.AnyReadOnlyAsync(databaseKey, [collectionId]);

    /// <summary>
    /// Runs a toolbar command that changes the text, or says why the clip shown can't be edited.
    /// </summary>
    private void EditText(Func<Task> edit) => Dispatcher.Invoke(async () =>
    {
        if (!TextEditor.IsReadOnly)
        {
            await edit();
            return;
        }

        _logger.LogDebug("[ClipViewer] Edit refused: the text shown is read-only");
        if (IsReadOnlyDatabase())
            _messenger.Send(new StatusUpdateEvent(DatabaseMessages.ReadOnly, true));
        else if (await IsInReadOnlyCollectionAsync(_currentClip?.CollectionId))
            _messenger.Send(new StatusUpdateEvent(CollectionMessages.ReadOnly, true));
    });

    /// <summary>
    /// An edit of the text shown, without its changes yet, or null if that text can't be edited.
    /// </summary>
    private ClipEdit? CreateEdit() =>
        _textFormatClipDataId is { } clipDataId && !TextEditor.IsReadOnly &&
        !string.IsNullOrEmpty(_textFormatDatabaseKey) && _textBlobs.TryGetValue(clipDataId, out var blob)
            ? new ClipEdit(_textFormatDatabaseKey, blob.ClipId, clipDataId, blob, blob.Data)
            : null;

    /// <summary>
    /// Saves the edits not saved yet, including what was typed just now and is still being read from the editor.
    /// </summary>
    private async Task SavePendingEditsAsync(bool putOnClipboard)
    {
        try
        {
            await TextEditor.PendingTextRead.WaitAsync(_editorTimeout);
        }
        catch (TimeoutException ex)
        {
            _logger.LogWarning(ex, "[ClipViewer] The text editor didn't answer; saving the edits known so far");
        }

        await _pendingEdits.SaveAsync(putOnClipboard);
    }

    /// <summary>
    /// Saves the edits not saved yet and closes the editors for good. For a window that closes; one that only hides keeps them.
    /// </summary>
    public async Task CloseEditorsAsync()
    {
        var text = TextEditor.Text;
        try
        {
            await TextEditor.ReceiveMessagesAsync().WaitAsync(_editorTimeout);
            await SavePendingEditsAsync(false);

            // Typed just as the window closed, when this control had already stopped following the editor
            if (TextEditor.Text != text && CreateEdit()?.PreviousText != TextEditor.Text)
            {
                OnTextEditorTextChanged(this, EventArgs.Empty);
                await _pendingEdits.SaveAsync(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ClipViewer] Failed to save the last edits before the editors closed");
        }

        TextEditor.Dispose();
        MarkdownViewer.CloseEditor();
    }

    /// <summary>
    /// Makes the text shown read-only after its edit was refused, unless the editor shows another clip by now.
    /// </summary>
    private void StopEditing(ClipEdit edit)
    {
        if (_textFormatClipDataId != edit.ClipDataId)
            return;

        TextEditor.IsReadOnly = true;
        _pendingEdits.Discard(edit.ClipId);
    }

    /// <summary>
    /// Saves an edit to the clip it was made in, which the editor may no longer show.
    /// </summary>
    private async Task SaveEditAsync(ClipEdit edit, bool putOnClipboard)
    {
        // A read-only Database's clips are never saved
        if (IsReadOnlyDatabase(edit.DatabaseKey))
        {
            _logger.LogDebug("[ClipViewer] Edit of clip {ClipId} not saved: its database is read-only", edit.ClipId);
            return;
        }

        try
        {
            // Create repositories using factory
            var blobRepository = _databaseContextFactory.GetBlobRepository(edit.DatabaseKey);
            var monacoStateRepository = _databaseContextFactory.GetMonacoEditorStateRepository(edit.DatabaseKey);
            var clipRepository = _databaseContextFactory.GetClipRepository(edit.DatabaseKey);

            var clip = await clipRepository.GetByIdAsync(edit.ClipId);
            if (clip == null)
            {
                _logger.LogDebug("[ClipViewer] Edit of clip {ClipId} not saved: the clip was deleted", edit.ClipId);
                return;
            }

            // Read Only can be set, or the clip moved, after the clip was shown
            if (await IsInReadOnlyCollectionAsync(edit.DatabaseKey, clip.CollectionId))
            {
                _logger.LogDebug("[ClipViewer] Edit of clip {ClipId} not saved: its collection is read-only", edit.ClipId);
                StopEditing(edit);
                _messenger.Send(new StatusUpdateEvent(CollectionMessages.ReadOnly, true));
                return;
            }

            // The text of an encrypted clip is only ever stored encrypted
            if (edit.Text != null && clip.Encrypted)
            {
                if (!await SaveEncryptedTextAsync(edit, clip, edit.Text))
                {
                    StopEditing(edit);
                    return;
                }
            }
            else if (edit.Text != null)
            {
                var previousText = edit.Blob.Data;
                edit.Blob.Data = edit.Text;
                await blobRepository.UpdateTextAsync(edit.Blob);
                _logger.LogDebug("[ClipViewer] Saved text content ({TextLength} chars)", edit.Text.Length);

                // Update clip's ContentHash since the text content has changed
                // This prevents duplicate detection from treating the edited clip as a new clip
                var newHash = ContentHasher.HashText(edit.Text);
                if (clip.ContentHash != newHash)
                {
                    clip.ContentHash = newHash;

                    // Also update Checksum for ClipMate 7.5 compatibility
                    clip.Checksum = ContentHasher.Checksum(newHash);

                    _logger.LogDebug("[ClipViewer] Updated ContentHash after text edit");
                }

                // Update clip title if AutoChangeClipTitles is enabled AND CustomTitle is false
                // If CustomTitle=true, the user manually renamed the clip and title should never auto-update
                var previousTitle = clip.Title;
                if (_configurationService.Configuration.Preferences.AutoChangeClipTitles && !clip.CustomTitle)
                {
                    var newTitle = GenerateClipTitle(edit.Text);
                    if (clip.Title != newTitle)
                    {
                        clip.Title = newTitle;
                        _logger.LogInformation("[ClipViewer] Updated the title of clip {ClipId} from its text", clip.Id);
                        _messenger.Send(new ClipUpdatedMessage(clip.Id, newTitle));
                    }
                }
                else if (clip.CustomTitle)
                    _logger.LogDebug("[ClipViewer] Skipped title update - CustomTitle flag is set");

                // Save all clip changes (hash, checksum, and possibly title)
                await clipRepository.UpdateAsync(clip);
                RecordTextChange(edit.DatabaseKey, clip, previousText, edit.Text, previousTitle, clip.Title);
            }

            // Save language and view state to MonacoEditorState
            var editorState = await monacoStateRepository.GetByClipDataIdAsync(edit.ClipDataId)
                              ?? new MonacoEditorState
                              {
                                  Id = Guid.NewGuid(),
                                  ClipDataId = edit.ClipDataId,
                              };

            if (edit.Language != null)
            {
                editorState.Language = edit.Language;
                _logger.LogDebug("[ClipViewer] Saved language: {Language}", edit.Language);
            }

            // Only fetch view state if text changed (cursor/scroll might have moved)
            // If only language changed, skip the round trip to Monaco
            if (edit.Text != null && _textFormatClipDataId == edit.ClipDataId)
            {
                try
                {
                    var viewState = await TextEditor.SaveViewStateAsync().WaitAsync(_editorTimeout);
                    if (!string.IsNullOrEmpty(viewState))
                    {
                        editorState.ViewState = viewState;
                        _logger.LogDebug("[ClipViewer] Saved view state ({ViewStateLength} chars)", viewState.Length);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to save view state for text editor");
                }
            }
            else
                _logger.LogDebug("[ClipViewer] Skipped view state fetch (language-only change)");

            editorState.LastModified = DateTime.UtcNow;
            await monacoStateRepository.UpsertAsync(editorState);

            _logger.LogInformation("[ClipViewer] Saved text editor changes (text: {TextChanged}, language: {LanguageChanged})",
                edit.Text != null, edit.Language != null);

            // Update clipboard with the edited content if text changed, unless another clip was selected meanwhile
            if (edit.Text != null && putOnClipboard && (_requestedClipId ?? edit.ClipId) == edit.ClipId)
                await UpdateClipboardAfterEditAsync(edit);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving text editor changes");
            MessageBox.Show($"Error saving text: {ex.Message}", "Save Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Saves the text of an encrypted clip that is unlocked, encrypted with the passphrase that unlocked it, or says why it can't.
    /// </summary>
    private async Task<bool> SaveEncryptedTextAsync(ClipEdit edit, Clip clip, string newText)
    {
        try
        {
            using var passphrase = EncryptionKeyDialogViewModel.GetPassphraseForClip(clip.Id);
            if (passphrase == null)
            {
                _logger.LogDebug("[ClipViewer] Edit of encrypted clip {ClipId} not saved: its passphrase isn't remembered", clip.Id);
                _messenger.Send(new StatusUpdateEvent(EncryptionMessages.EditNeedsPassphrase, true));
                return false;
            }

            var newTitle = _configurationService.Configuration.Preferences.AutoChangeClipTitles && !clip.CustomTitle
                ? GenerateClipTitle(newText)
                : null;

            using var key = EncryptionKey.FromPassphrase(new NetworkCredential(null, passphrase).Password);
            await _clipService.SaveEncryptedTextAsync(edit.DatabaseKey, clip.Id, edit.ClipDataId, newText, newTitle, key);

            // The text shown is the cached one, which stays current until the clip is locked
            edit.Blob.Data = newText;
            if (newTitle != null)
                _messenger.Send(new ClipUpdatedMessage(clip.Id, newTitle));

            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or CryptographicException)
        {
            _logger.LogWarning(ex, "[ClipViewer] Edit of encrypted clip {ClipId} not saved", clip.Id);
            _messenger.Send(new StatusUpdateEvent(EncryptionMessages.EditNotSaved, true));
            return false;
        }
    }

    /// <summary>
    /// Remembers an edit of the clip shown for Edit > Undo.
    /// </summary>
    private void RecordTextChange(string databaseKey, Clip clip, string previousText, string newText, string? previousTitle, string? changedTitle)
    {
        // The editor changes line endings as it loads a clip, which is not an edit
        if (previousText.ReplaceLineEndings("\n") == newText.ReplaceLineEndings("\n"))
            return;

        // The text of an encrypted clip must not be kept once the clip is locked again
        if (clip.Encrypted)
            return;

        _undoService.Record(new UndoableTextChange(databaseKey, [new ClipTextChange(clip.Id, previousText, previousTitle, changedTitle)]));
    }

    /// <summary>
    /// Updates the Windows clipboard with the currently edited clip's content.
    /// Called after saving changes to ensure clipboard reflects the latest edits.
    /// </summary>
    private async Task UpdateClipboardAfterEditAsync(ClipEdit edit)
    {
        try
        {
            await _currentClipWriter.MakeCurrentAsync(edit.DatabaseKey, edit.ClipId);
            _logger.LogInformation("[ClipViewer] Updated clipboard after editing clip: {ClipId}", edit.ClipId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ClipViewer] Failed to update clipboard after edit");
            // Don't show error to user - clipboard update failure shouldn't interrupt editing workflow
        }
    }

    #endregion

    #region Helper Methods

    private async Task WaitForMonacoInitializationAsync(MonacoEditorControl editor, int timeoutMs = 10000, CancellationToken cancellationToken = default)
    {
        var editorName = ReferenceEquals(editor, TextEditor)
            ? "TextEditor"
            : "HtmlEditor";

        _logger.LogTrace("Waiting for {EditorName} initialization - IsInitialized: {IsInitialized}", editorName, editor.IsInitialized);

        if (editor.IsInitialized)
        {
            _logger.LogTrace("{EditorName} already initialized", editorName);
            return;
        }

        var startTime = DateTime.UtcNow;
        var attempts = 0;
        while (!editor.IsInitialized && (DateTime.UtcNow - startTime).TotalMilliseconds < timeoutMs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempts++;
            await Task.Delay(50, cancellationToken);
        }

        if (!editor.IsInitialized)
            _logger.LogWarning("{EditorName} failed to initialize within {TimeoutMs}ms after {Attempts} attempts", editorName, timeoutMs, attempts);
        else
        {
            _logger.LogTrace("{EditorName} initialized successfully after {Attempts} attempts ({ElapsedMs}ms)",
                editorName, attempts, (DateTime.UtcNow - startTime).TotalMilliseconds);
        }
    }

    private void ResetAllTabs()
    {
        // Hide all tabs first to ensure clean state
        //HideAllTabs();

        // Reset editor - if not initialized, SetTextAsync will return early
        TextEditor.Text = string.Empty;
        // Don't reset HtmlPreview here - it will be initialized when HTML tab loads
        RtfViewer.CreateNewDocument();
        _currentRawHtml = null;
        _currentRawRtf = null;
        MarkdownViewer.ViewModel.Clear();
        BitmapViewer.Source = null;
        PictureViewer.Source = null;
        HexViewer.Stream = null!;
        _binaryFormats.Clear();
        BinaryFormatComboBox.Items.Clear();
    }

    private void HideAllTabs()
    {
        TextTab.Visibility = Visibility.Collapsed;
        HtmlTab.Visibility = Visibility.Collapsed;
        RtfTab.Visibility = Visibility.Collapsed;
        MarkdownTab.Visibility = Visibility.Collapsed;
        BitmapTab.Visibility = Visibility.Collapsed;
        PictureTab.Visibility = Visibility.Collapsed;
        BinaryTab.Visibility = Visibility.Collapsed;
        MarkdownViewer.ViewModel.Clear();
    }

    private Task ShowEncryptedPlaceholderAsync()
    {
        // Nothing of the clip stays behind, not even in a tab that isn't shown
        _textFormatClipDataId = null;
        ResetAllTabs();
        HtmlPreview.Text = string.Empty;
        HtmlSourceUrlEdit.EditValue = null;

        // Show text tab with encrypted message
        TextTab.Visibility = Visibility.Visible;
        FormatTabControl.SelectedItem = TextTab;
        TextEditor.Text = _configurationService.Configuration.Encryption.AutoPromptForDecryption
            ? "🔒 This clip is encrypted.\n\nSelect the clip in the list to decrypt it for viewing."
            : "🔒 This clip is encrypted.\n\nTo be asked for the passphrase when you select it, turn on Auto-prompt for decryption in the Encryption options.";
        TextEditor.IsReadOnly = true;

        _logger.LogInformation("[ClipViewer] Showing encrypted placeholder");
        return Task.CompletedTask;
    }

    private void SelectFirstAvailableTab()
    {
        // Try to respect user's preferred default view first
        var preferences = _configurationService.Configuration.Preferences;
        var defaultView = preferences.DefaultEditorView;

        // First, try the user's preferred view
        switch (defaultView)
        {
            case EditorViewType.Text:
            case EditorViewType.Unicode:
                if (TextTab.Visibility == Visibility.Visible)
                {
                    FormatTabControl.SelectedItem = TextTab;
                    return;
                }

                break;
            case EditorViewType.Html:
                if (HtmlTab.Visibility == Visibility.Visible)
                {
                    FormatTabControl.SelectedItem = HtmlTab;
                    return;
                }

                break;
            case EditorViewType.Rtf:
                if (RtfTab.Visibility == Visibility.Visible)
                {
                    FormatTabControl.SelectedItem = RtfTab;
                    return;
                }

                break;
            case EditorViewType.Markdown:
                if (MarkdownTab.Visibility == Visibility.Visible)
                {
                    FormatTabControl.SelectedItem = MarkdownTab;
                    return;
                }

                break;
            case EditorViewType.Picture:
                if (PictureTab.Visibility == Visibility.Visible)
                {
                    FormatTabControl.SelectedItem = PictureTab;
                    return;
                }

                break;
            case EditorViewType.Bitmap:
                if (BitmapTab.Visibility == Visibility.Visible)
                {
                    FormatTabControl.SelectedItem = BitmapTab;
                    return;
                }

                break;
            case EditorViewType.Binary:
                if (BinaryTab.Visibility == Visibility.Visible)
                {
                    FormatTabControl.SelectedItem = BinaryTab;
                    return;
                }

                break;
        }

        // Fallback: select first available in priority order (Text > HTML > RTF > Picture > Bitmap > Binary)
        if (TextTab.Visibility == Visibility.Visible)
            FormatTabControl.SelectedItem = TextTab;
        else if (HtmlTab.Visibility == Visibility.Visible)
            FormatTabControl.SelectedItem = HtmlTab;
        else if (RtfTab.Visibility == Visibility.Visible)
            FormatTabControl.SelectedItem = RtfTab;
        else if (PictureTab.Visibility == Visibility.Visible)
            FormatTabControl.SelectedItem = PictureTab;
        else if (BitmapTab.Visibility == Visibility.Visible)
            FormatTabControl.SelectedItem = BitmapTab;
        else if (BinaryTab.Visibility == Visibility.Visible)
            FormatTabControl.SelectedItem = BinaryTab;
    }

    /// <summary>
    /// Applies editor settings from preferences configuration.
    /// </summary>
    private void ApplyEditorSettings()
    {
        var preferences = _configurationService.Configuration.Preferences;

        // Apply Binary tab visibility
        BinaryTab.Visibility = preferences.EnableBinaryView
            ? Visibility.Visible
            : Visibility.Collapsed;

        // Push updated Monaco options (e.g. theme) to the already-open editors
        _ = TextEditor.UpdateOptionsAsync();
        _ = MarkdownViewer.ApplyEditorSettingsAsync();

        _logger.LogDebug("[ClipViewer] Applied editor settings - BinaryTab visible: {BinaryVisible}",
            preferences.EnableBinaryView);
    }

    /// <summary>
    /// Sets the default active tab based on preferences.
    /// </summary>
    private void SetDefaultActiveTab()
    {
        // SelectFirstAvailableTab now handles both preference and fallback logic
        SelectFirstAvailableTab();

        var preferences = _configurationService.Configuration.Preferences;
        _logger.LogDebug("[ClipViewer] Set active tab based on preference: {DefaultView}", preferences.DefaultEditorView);
    }

    /// <summary>
    /// Generates a clip title from text content (first line, max 100 characters).
    /// </summary>
    private static string GenerateClipTitle(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "Empty Clip";

        // Get first line using span to avoid allocations
        var textSpan = text.AsSpan();
        var lineEndIndex = textSpan.IndexOfAny('\r', '\n');

        var firstLine = lineEndIndex >= 0
            ? textSpan[..lineEndIndex].Trim()
            : textSpan.Trim();

        if (firstLine.IsEmpty)
            return "Empty Clip";

        // Limit to 100 characters
        return firstLine.Length > 100
            ? string.Concat(firstLine[..100], "...")
            : firstLine.ToString();
    }

    private BitmapImage BytesToBitmapImage(byte[] data)
    {
        byte[]? rentedBuffer = null;
        try
        {
            // For large images, use pooled buffer; for small ones, use data directly
            var usePool = data.Length > 85000; // LOH threshold

            if (usePool)
            {
                rentedBuffer = ArrayPool<byte>.Shared.Rent(data.Length);
                data.CopyTo(rentedBuffer.AsSpan());
                using var stream = new MemoryStream(rentedBuffer, 0, data.Length, false);
                return CreateBitmapFromStream(stream);
            }
            else
            {
                using var stream = new MemoryStream(data, false);
                return CreateBitmapFromStream(stream);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating BitmapImage from {Size} bytes", data.Length);
            throw;
        }
        finally
        {
            if (rentedBuffer != null)
                ArrayPool<byte>.Shared.Return(rentedBuffer);
        }
    }

    private static BitmapImage CreateBitmapFromStream(Stream stream)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static string FormatBytes(int bytes)
    {
        string[] sizes = ["B", "KB", "MB", "GB"];
        double len = bytes;
        var order = 0;
        while (len >= 1024 && order < sizes.Length - 1)
        {
            order++;
            len /= 1024;
        }

        return $"{len:0.##} {sizes[order]}";
    }

    #endregion

    #region Toolbar Command Wiring

    private void WireToolbarCommands()
    {
        // Subscribe to toolbar ViewModel property changes
        _toolbarViewModel.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName == nameof(_toolbarViewModel.IsWordWrapEnabled))
                await TextEditor.SetWordWrapAsync(_toolbarViewModel.IsWordWrapEnabled);
            else if (e.PropertyName == nameof(_toolbarViewModel.ShowNonPrintingCharacters))
                await TextEditor.SetRenderWhitespaceAsync(_toolbarViewModel.ShowNonPrintingCharacters);
        };

        // Wire up toolbar command handlers
        _toolbarViewModel.OnCutRequested = () => EditText(HandleCutAsync);
        _toolbarViewModel.OnCopyRequested = () => Dispatcher.Invoke(async () => await HandleCopyAsync());
        _toolbarViewModel.OnPasteRequested = () => EditText(HandlePasteAsync);
        _toolbarViewModel.OnRemoveLineBreaksRequested = mode => EditText(() => HandleRemoveLineBreaksAsync(mode));
        _toolbarViewModel.OnConvertCaseRequested = caseType => EditText(() => HandleConvertCaseAsync(caseType));
        _toolbarViewModel.OnConvertEncodingRequested = operation => EditText(() => HandleConvertEncodingAsync(operation));
        _toolbarViewModel.OnSetAsTitleRequested = () => EditText(HandleSetAsTitleAsync);
        _toolbarViewModel.OnTrimRequested = () => EditText(HandleTrimAsync);
        _toolbarViewModel.OnCheckSpellingRequested = () => EditText(HandleCheckSpellingAsync);
        _toolbarViewModel.OnShiftRequested = (right, anyCharacter) => EditText(() => HandleShiftAsync(right, anyCharacter));
        _toolbarViewModel.OnOpenTextCleanupDialogRequested = () => EditText(() => { HandleOpenTextCleanupDialog(); return Task.CompletedTask; });
        _toolbarViewModel.OnUndoRequested = () => EditText(HandleUndoAsync);
        _toolbarViewModel.OnFindRequested = () => Dispatcher.Invoke(async () => await HandleFindAsync());
        _toolbarViewModel.OnShowHelpRequested = () => Dispatcher.Invoke(HandleShowHelp);
        _toolbarViewModel.OnLanguageChanged = language => Dispatcher.Invoke(() => TextEditor.Language = language);
    }

    private async Task HandleCutAsync()
    {
        try
        {
            var selectedText = await TextEditor.GetSelectedTextAsync();
            if (!string.IsNullOrEmpty(selectedText))
            {
                OwnClipboardCopy.SetText(selectedText);
                await TextEditor.ReplaceSelectionAsync(string.Empty);
                _logger.LogDebug("Cut {Length} characters", selectedText.Length);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cutting text");
        }
    }

    private async Task HandleCopyAsync()
    {
        try
        {
            var selectedText = await TextEditor.GetSelectedTextAsync();
            if (!string.IsNullOrEmpty(selectedText))
            {
                OwnClipboardCopy.SetText(selectedText);
                _logger.LogDebug("Copied {Length} characters", selectedText.Length);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error copying text");
        }
    }

    private async Task HandlePasteAsync()
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                var text = Clipboard.GetText();
                await TextEditor.ReplaceSelectionAsync(text);
                _logger.LogDebug("Pasted {Length} characters", text.Length);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error pasting text");
        }
    }

    private async Task HandleRemoveLineBreaksAsync(string mode)
    {
        try
        {
            var text = await TextEditor.GetTextAsync();
            if (string.IsNullOrEmpty(text))
                return;

            var lineBreakMode = mode switch
            {
                "PreserveParagraphs" => LineBreakMode.PreserveParagraphs,
                "RemoveAll" => LineBreakMode.RemoveAll,
                "UrlCrunch" => LineBreakMode.UrlCrunch,
                var _ => LineBreakMode.PreserveParagraphs,
            };

            var result = _textTransformService.RemoveLineBreaks(text, lineBreakMode);
            await TextEditor.ReplaceAllTextAsync(result);
            _logger.LogDebug("Removed line breaks with mode: {Mode}", mode);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error removing line breaks");
        }
    }

    private async Task HandleConvertCaseAsync(string caseType)
    {
        try
        {
            var selectedText = await TextEditor.GetSelectedTextAsync();
            var text = string.IsNullOrEmpty(selectedText)
                ? await TextEditor.GetTextAsync()
                : selectedText;

            if (string.IsNullOrEmpty(text))
                return;

            var conversion = caseType switch
            {
                "Uppercase" => CaseConversion.Uppercase,
                "Lowercase" => CaseConversion.Lowercase,
                "TitleCase" => CaseConversion.TitleCase,
                "SentenceCase" => CaseConversion.SentenceCase,
                "InvertCase" => CaseConversion.InvertCase,
                var _ => CaseConversion.Uppercase,
            };

            var result = _textTransformService.ConvertCase(text, conversion);

            if (string.IsNullOrEmpty(selectedText))
                await TextEditor.ReplaceAllTextAsync(result);
            else
                await TextEditor.ReplaceSelectionAsync(result);

            _logger.LogDebug("Converted case to: {CaseType}", caseType);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error converting case");
        }
    }

    /// <summary>
    /// Encodes or decodes the editor's text: the selection if there is one, otherwise all of it.
    /// </summary>
    private async Task HandleConvertEncodingAsync(TextEncodingOperation operation)
    {
        try
        {
            var selectedText = await TextEditor.GetSelectedTextAsync();
            var text = string.IsNullOrEmpty(selectedText)
                ? await TextEditor.GetTextAsync()
                : selectedText;

            if (string.IsNullOrEmpty(text))
                return;

            var result = _textTransformService.ConvertEncoding(text, operation);
            if (result == null)
            {
                _messenger.Send(new StatusUpdateEvent("The text wasn't changed: it isn't Base64, or what it holds isn't text", true));
                return;
            }

            if (string.IsNullOrEmpty(selectedText))
                await TextEditor.ReplaceAllTextAsync(result);
            else
                await TextEditor.ReplaceSelectionAsync(result);

            _logger.LogDebug("Converted the text's encoding: {Operation}", operation);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error converting the text's encoding");
        }
    }

    /// <summary>
    /// Makes the text selected in the editor the clip's title.
    /// </summary>
    private async Task HandleSetAsTitleAsync()
    {
        if (ClipId is not { } clipId || string.IsNullOrEmpty(_textFormatDatabaseKey) || _textFormatClipDataId == null)
            return;

        var databaseKey = _textFormatDatabaseKey;
        _messenger.Send(new SetClipTitleRequestedEvent(databaseKey, clipId, await TextEditor.GetSelectedTextAsync()));
    }

    /// <summary>
    /// Checks the spelling of the text being edited with the Check Spelling dialog, one misspelling at a time. Each
    /// change is made in the editor, so Undo takes it back and the clip is saved as after any other edit.
    /// </summary>
    private async Task HandleCheckSpellingAsync()
    {
        try
        {
            // F7 can arrive inside an input-synchronous call, where Windows refuses the spell checker's COM calls
            // (RPC_E_CANTCALLOUT_ININPUTSYNCCALL), so let that call return first
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);

            var spellCheckService = ((App)Application.Current).ServiceProvider.GetRequiredService<ISpellCheckService>();
            if (!spellCheckService.IsAvailable)
            {
                MessageBox.Show($"Spell checking is not available.\n\n{spellCheckService.UnavailableReason}",
                    "Check Spelling", MessageBoxButton.OK, MessageBoxImage.Information);

                return;
            }

            FormatTabControl.SelectedItem = TextTab;

            var text = await TextEditor.GetTextAsync();
            if (string.IsNullOrWhiteSpace(text))
                return;

            var viewModel = new SpellCheckViewModel(spellCheckService, text,
                (start, length) => TextEditor.SelectRangeAsync(start, length),
                async (start, length, replacement) =>
                {
                    await TextEditor.SelectRangeAsync(start, length);
                    await TextEditor.ReplaceSelectionAsync(replacement);
                });

            await viewModel.StartAsync();
            if (viewModel.IsFinished)
            {
                MessageBox.Show("No spelling errors were found.", "Check Spelling", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new SpellCheckDialog(viewModel) { Owner = Window.GetWindow(this) };
            dialog.ShowDialog();

            if (viewModel.IsFinished)
                MessageBox.Show("The spelling check is complete.", "Check Spelling", MessageBoxButton.OK, MessageBoxImage.Information);

            _logger.LogDebug("Spelling check changed {Count} word(s)", viewModel.ChangedCount);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking spelling");
        }
    }

    /// <summary>
    /// Shift Left / Shift Right on the editor's text: the selection if there is one, otherwise all of it.
    /// </summary>
    private async Task HandleShiftAsync(bool right, bool anyCharacter)
    {
        try
        {
            var selectedText = await TextEditor.GetSelectedTextAsync();
            var text = string.IsNullOrEmpty(selectedText)
                ? await TextEditor.GetTextAsync()
                : selectedText;

            if (string.IsNullOrEmpty(text))
                return;

            var result = right
                ? _textTransformService.ShiftRight(text)
                : _textTransformService.ShiftLeft(text, anyCharacter);

            if (string.IsNullOrEmpty(selectedText))
                await TextEditor.ReplaceAllTextAsync(result);
            else
                await TextEditor.ReplaceSelectionAsync(result);

            _logger.LogDebug("Shifted text {Direction}", right ? "right" : "left");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error shifting text");
        }
    }

    private async Task HandleTrimAsync()
    {
        try
        {
            var text = await TextEditor.GetTextAsync();
            if (string.IsNullOrEmpty(text))
                return;

            var result = _textTransformService.TrimText(text);
            await TextEditor.ReplaceAllTextAsync(result);
            _logger.LogDebug("Trimmed text");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error trimming text");
        }
    }

    private async void HandleOpenTextCleanupDialog()
    {
        try
        {
            // Get current text from editor
            var currentText = await TextEditor.GetTextAsync();

            if (string.IsNullOrEmpty(currentText))
            {
                MessageBox.Show("No text to clean up.", "Text Cleanup", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Create and show dialog on UI thread
            await Dispatcher.InvokeAsync(() =>
            {
                // Get dialog from DI container
                var app = (App)Application.Current;
                var dialog = app.ServiceProvider.GetRequiredService<TextCleanupDialog>();

                // Set owner to prevent focus issues
                dialog.Owner = Application.Current.GetDialogOwner();

                // Show dialog and get result
                var result = dialog.ShowDialog();

                if (result == true)
                {
                    // Apply cleaned text to editor
                    Dispatcher.InvokeAsync(async () =>
                    {
                        var cleaned = _textTransformService.CleanUpText(currentText, dialog.Options);
                        await TextEditor.ReplaceAllTextAsync(cleaned);
                        _logger.LogInformation("Text cleanup applied - {Length} characters", cleaned.Length);
                    });
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error opening Text Cleanup dialog");
            MessageBox.Show($"Error opening Text Cleanup dialog: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task HandleUndoAsync()
    {
        try
        {
            await TextEditor.TriggerUndoAsync();
            _logger.LogDebug("Undo triggered");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error triggering undo");
        }
    }

    /// <summary>
    /// Whether a key pressed in <paramref name="source" /> is for the text editor's open find box.
    /// </summary>
    public bool IsFindOpenFor(DependencyObject? source) =>
        source != null && TextEditor.IsFindOpen && TextEditor.IsAncestorOf(source);

    private async Task HandleFindAsync()
    {
        try
        {
            await TextEditor.TriggerFindAsync();
            _logger.LogDebug("Find dialog triggered");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error triggering find");
        }
    }

    private void HandleShowHelp()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "https://jeremy.browns.info/ClipMate/user-interface/preview-edit/",
            UseShellExecute = true,
        });
    }

    #endregion
}
