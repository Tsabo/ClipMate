using System.Collections.Specialized;
using System.ComponentModel;
using ClipMate.App.Models.TreeNodes;
using ClipMate.App.Services;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Platform.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for the main application window.
/// Orchestrates child ViewModels and coordinates the three-pane interface.
/// Manages window state and application-level concerns.
/// </summary>
public partial class ExplorerWindowViewModel : ObservableObject,
    IRecipient<ClipSelectedEvent>,
    IRecipient<ClipUpdatedMessage>,
    IRecipient<ImageDimensionsLoadedEvent>,
    IRecipient<ClipboardCopiedEvent>,
    IRecipient<ShortcutModeStatusMessage>,
    IRecipient<StatusUpdateEvent>,
    IRecipient<ReloadClipsRequestedEvent>,
    IDisposable
{
    private readonly ICollectionService _collectionService;
    private readonly IConfigurationService _configurationService;
    private readonly IFolderService _folderService;
    private readonly ILogger<ExplorerWindowViewModel>? _logger;
    private readonly IMessenger _messenger;
    private readonly ITemplateService _templateService;
    private Task? _initialization;

    public ExplorerWindowViewModel(CollectionTreeViewModel collectionTreeViewModel,
        ClipListViewModel clipListViewModel,
        PreviewPaneViewModel previewPaneViewModel,
        SearchViewModel searchViewModel,
        QuickPasteToolbarViewModel quickPasteToolbarViewModel,
        MainMenuViewModel mainMenuViewModel,
        ICollectionService collectionService,
        IFolderService folderService,
        ITemplateService templateService,
        IMessenger messenger,
        IConfigurationService configurationService,
        ILogger<ExplorerWindowViewModel>? logger = null)
    {
        CollectionTree = collectionTreeViewModel ?? throw new ArgumentNullException(nameof(collectionTreeViewModel));
        PrimaryClipList = clipListViewModel ?? throw new ArgumentNullException(nameof(clipListViewModel));
        PreviewPane = previewPaneViewModel ?? throw new ArgumentNullException(nameof(previewPaneViewModel));
        Search = searchViewModel ?? throw new ArgumentNullException(nameof(searchViewModel));
        QuickPasteToolbarViewModel = quickPasteToolbarViewModel ?? throw new ArgumentNullException(nameof(quickPasteToolbarViewModel));
        MainMenu = mainMenuViewModel ?? throw new ArgumentNullException(nameof(mainMenuViewModel));
        _collectionService = collectionService ?? throw new ArgumentNullException(nameof(collectionService));
        _folderService = folderService ?? throw new ArgumentNullException(nameof(folderService));
        _templateService = templateService ?? throw new ArgumentNullException(nameof(templateService));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _logger = logger;

        // Subscribe to clip collection changes to update status bar statistics
        PrimaryClipList.Clips.CollectionChanged += OnClipsCollectionChanged;
        PrimaryClipList.PropertyChanged += OnClipListPropertyChanged;
        CollectionTree.PropertyChanged += OnCollectionTreePropertyChanged;

        // Subscribe to messenger events for status bar updates
        _messenger.Register<ClipSelectedEvent>(this);
        _messenger.Register<ClipUpdatedMessage>(this);
        _messenger.Register<ImageDimensionsLoadedEvent>(this);
        _messenger.Register<ClipboardCopiedEvent>(this);
        _messenger.Register<ShortcutModeStatusMessage>(this);
        _messenger.Register<StatusUpdateEvent>(this);
        _messenger.Register<ReloadClipsRequestedEvent>(this);
    }

    /// <summary>
    /// Whether the clip list shows thumbnails instead of rows. Remembered between sessions.
    /// </summary>
    public bool ShowsThumbnails
    {
        get => _configurationService.Configuration.Preferences.ExplorerShowsThumbnails;
        set
        {
            var preferences = _configurationService.Configuration.Preferences;
            if (preferences.ExplorerShowsThumbnails == value)
                return;

            preferences.ExplorerShowsThumbnails = value;
            OnPropertyChanged();
            _ = SaveSettingsAsync();
        }
    }

    private async Task SaveSettingsAsync()
    {
        try
        {
            await _configurationService.SaveAsync();
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Could not save how the clip list is shown");
        }
    }

    /// <summary>
    /// Loads the collections and the active collection's clips, once: at startup, so the Scroll Next / Previous
    /// hotkeys work from the tray, and again harmlessly when the window is first shown.
    /// </summary>
    public Task InitializeAsync() => _initialization ??= LoadAsync();

    private async Task LoadAsync()
    {
        try
        {
            SetBusy(true, "Loading collections...");

            // Refresh loaded databases for menu visibility
            MainMenu.RefreshLoadedDatabases();

            // Load collections and folders
            _logger?.LogInformation("Loading collections and folders");
            await CollectionTree.LoadAsync();

            // Expand the first database and find the Inbox collection
            var firstDatabase = CollectionTree.RootNodes.OfType<DatabaseTreeNode>().FirstOrDefault();
            if (firstDatabase != null)
            {
                firstDatabase.IsExpanded = true;

                // Try to find the Inbox collection (default collection)
                var inboxCollection = firstDatabase.Children.OfType<CollectionTreeNode>()
                    .FirstOrDefault(p => p.Name.Equals("Inbox", StringComparison.OrdinalIgnoreCase));

                // If no Inbox collection exists, fall back to the first collection
                var targetCollection = inboxCollection ?? firstDatabase.Children.OfType<CollectionTreeNode>().FirstOrDefault();

                if (targetCollection != null)
                {
                    targetCollection.IsExpanded = true;

                    // Set this collection as the active collection for new clips
                    // Find the database key by traversing up from target node
                    var databaseKey = GetDatabaseKeyForNode(targetCollection);
                    if (string.IsNullOrEmpty(databaseKey))
                        _logger?.LogWarning("Could not determine database key for target collection");
                    else
                        await _collectionService.SetActiveAsync(targetCollection.Collection.Id, databaseKey);

                    // Check if this is a default collection (Inbox, Safe, Overflow)
                    var isDefaultCollection = targetCollection.Name.Equals("Inbox", StringComparison.OrdinalIgnoreCase) ||
                                              targetCollection.Name.Equals("Safe", StringComparison.OrdinalIgnoreCase) ||
                                              targetCollection.Name.Equals("Overflow", StringComparison.OrdinalIgnoreCase);

                    if (isDefaultCollection)
                    {
                        // Default collections don't have folders - select the collection itself
                        targetCollection.IsSelected = true;
                        CollectionTree.SelectedNode = targetCollection;

                        _logger?.LogInformation("{CollectionName} collection selected and set as active (default collection, no folders)", targetCollection.Name);
                    }
                    else
                    {
                        // User-defined collection - try to find an Inbox folder within it
                        var inboxFolder = targetCollection.Children.OfType<FolderTreeNode>()
                            .FirstOrDefault(p => p.Name.Equals("Inbox", StringComparison.OrdinalIgnoreCase));

                        if (inboxFolder != null)
                        {
                            inboxFolder.IsSelected = true;
                            CollectionTree.SelectedNode = inboxFolder;

                            // Set Inbox folder as the active folder for new clips
                            await _folderService.SetActiveAsync(inboxFolder.Folder.Id);

                            _logger?.LogInformation("Inbox folder selected and set as active for new clips");
                        }
                        else
                        {
                            // No Inbox folder found, select the collection itself
                            targetCollection.IsSelected = true;
                            CollectionTree.SelectedNode = targetCollection;

                            _logger?.LogInformation("No Inbox folder found in collection {CollectionName}, selected collection", targetCollection.Name);
                        }
                    }
                }
            }

            _logger?.LogInformation("ExplorerWindow initialization completed successfully");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to initialize ExplorerWindow");
            SetStatus("Error loading data");
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>
    /// Sets the status message displayed in the status bar.
    /// </summary>
    /// <param name="message">The status message to display.</param>
    public void SetStatus(string message) => StatusMessage = message;

    /// <summary>
    /// Sets the busy state and optional status message.
    /// </summary>
    /// <param name="isBusy">Whether the application is busy.</param>
    /// <param name="message">Optional status message to display when busy.</param>
    public void SetBusy(bool isBusy, string? message = null)
    {
        IsBusy = isBusy;
        StatusMessage = isBusy
            ? message ?? string.Empty
            : string.Empty;
    }

    #region Helper Methods

    /// <summary>
    /// Gets the database configuration key for a tree node by traversing up to the database node.
    /// </summary>
    private static string? GetDatabaseKeyForNode(TreeNodeBase? node)
    {
        if (node == null)
            return null;

        // Traverse up the tree to find the DatabaseTreeNode
        var current = node;
        while (current != null)
        {
            if (current is DatabaseTreeNode dbNode)
                return dbNode.DatabasePath;

            current = current.Parent;
        }

        return null;
    }

    #endregion

    #region Status Bar Statistics

    /// <summary>
    /// Handles changes to the clip list collection to update status bar statistics.
    /// </summary>
    private void OnClipsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Clear selected clip reference when the list is cleared for another view; a page of clips added while it
        // loads is also a Reset, but keeps the selection
        if (e.Action == NotifyCollectionChangedAction.Reset && PrimaryClipList.Clips.Count == 0)
        {
            _selectedClip = null;
            _clipboardCopied = false;
        }

        UpdateStatusBarStatistics(_selectedClip);
    }

    /// <summary>
    /// Handles property changes from ClipListViewModel to update status message.
    /// </summary>
    private void OnClipListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ClipListViewModel.CurrentCollectionId) or nameof(ClipListViewModel.CurrentFolderId))
        {
            // Clear selected clip when collection/folder changes
            _selectedClip = null;
            _clipboardCopied = false;
            UpdateStatusMessage(_selectedClip);
        }
    }

    /// <summary>
    /// Handles property changes from CollectionTreeViewModel to update status message.
    /// </summary>
    private void OnCollectionTreePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CollectionTreeViewModel.SelectedNode))
        {
            _keptStatus = null;
            UpdateStatusMessage(_selectedClip);
        }
    }

    /// <summary>
    /// Shows the selected clip's title again when the clip was unlocked, locked or edited.
    /// </summary>
    public void Receive(ClipUpdatedMessage message) => UiThread.Queue(() =>
    {
        if (_selectedClip?.Id == message.ClipId)
            UpdateStatusMessage(_selectedClip);
    });

    /// <summary>
    /// Updates status bar statistics (bytes, characters, words) based on loaded clips.
    /// </summary>
    /// <param name="selectedClip">The currently selected clip, or null to show collection totals.</param>
    private void UpdateStatusBarStatistics(Clip? selectedClip)
    {
        long bytes = 0;
        long chars = 0;
        long words = 0;

        if (selectedClip != null && IsTextBasedClipType(selectedClip.Type))
        {
            // Show statistics for the selected text-based clip (Text, RichText, Html)
            bytes = selectedClip.Size;

            // If TextContent is loaded, use it for accurate counts
            if (string.IsNullOrEmpty(selectedClip.TextContent))
            {
                // Estimate from Size (Unicode text = 2 bytes per char)
                chars = selectedClip.Size / 2;
                words = EstimateWords(chars);
            }
            else
            {
                chars = selectedClip.TextContent.Length;
                words = CountWords(selectedClip.TextContent);
            }
        }
        else if (selectedClip is not { Type: ClipType.Image })
        {
            // Show collection totals when no clip is selected or non-text/non-image clip is selected
            var clips = PrimaryClipList.Clips;

            foreach (var clip in clips)
            {
                bytes += clip.Size;

                if (!IsTextBasedClipType(clip.Type))
                    continue;

                // If TextContent is loaded, use it for accurate counts
                if (string.IsNullOrEmpty(clip.TextContent))
                {
                    // Estimate from Size (Unicode text = 2 bytes per char)
                    var estimatedChars = clip.Size / 2;
                    chars += estimatedChars;
                    words += EstimateWords(estimatedChars);
                }
                else
                {
                    chars += clip.TextContent.Length;
                    words += CountWords(clip.TextContent);
                }
            }
        }

        TotalBytes = bytes;
        TotalChars = chars;
        TotalWords = words;

        UpdateStatusMessage(selectedClip);
    }

    /// <summary>
    /// Determines whether the clip type contains text content (Text, RichText, or Html).
    /// </summary>
    private static bool IsTextBasedClipType(ClipType type) =>
        type is ClipType.Text or ClipType.RichText or ClipType.Html;

    /// <summary>
    /// Updates the status message based on the current collection/folder selection and selected clip.
    /// </summary>
    /// <param name="selectedClip">The currently selected clip, or null to show collection info.</param>
    private void UpdateStatusMessage(Clip? selectedClip)
    {
        // A message kept until the user selects something (an "All Databases" summary) outlasts the list loading
        if (_keptStatus != null)
        {
            StatusMessage = _keptStatus;
            return;
        }

        var clipCount = PrimaryClipList.Clips.Count;

        // Empty state: no clips in collection and no clip selected
        if (clipCount == 0 && selectedClip == null)
        {
            StatusMessage = "ℹ There is nothing to display. Copy some data from an application, or select an existing clip.";
            return;
        }

        // Clip selected: show clip title with clipboard status
        if (selectedClip != null)
        {
            var clipTitle = selectedClip.Type == ClipType.Image
                ? $"Graphic: {selectedClip.CapturedAt:g}"
                : (selectedClip.Encrypted ? selectedClip.DisplayTitle : selectedClip.Title) ?? "Untitled Clip";

            var copiedSuffix = _clipboardCopied
                ? " Copied to the System Clipboard."
                : string.Empty;

            StatusMessage = $"📋Clip Item [{clipTitle}]{copiedSuffix}";
            return;
        }

        // Collection loaded: show collection information
        var selectedNode = CollectionTree.SelectedNode;
        var containerName = "Items";

        if (selectedNode is CollectionTreeNode collectionNode)
            containerName = collectionNode.Name;
        else if (selectedNode is FolderTreeNode folderNode)
            containerName = folderNode.Name;

        StatusMessage = $"ℹ Loaded - {clipCount} Items from [{containerName}]";
    }

    /// <summary>
    /// Counts words in text (whitespace-separated tokens).
    /// </summary>
    private static long CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        return text.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).LongLength;
    }

    /// <summary>
    /// Estimates word count from character count (average 5 chars per word + space).
    /// </summary>
    private static long EstimateWords(long charCount)
    {
        if (charCount == 0)
            return 0;

        // Average English word is ~5 characters + 1 space = 6 characters per word
        return charCount / 6;
    }

    #endregion

    #region Child ViewModels

    /// <summary>
    /// ViewModel for the collection tree (left pane).
    /// </summary>
    public CollectionTreeViewModel CollectionTree { get; }

    /// <summary>
    /// ViewModel for the primary clip list (middle pane).
    /// </summary>
    public ClipListViewModel PrimaryClipList { get; }

    /// <summary>
    /// ViewModel for the preview pane (right pane).
    /// </summary>
    public PreviewPaneViewModel PreviewPane { get; }

    /// <summary>
    /// ViewModel for the search panel.
    /// </summary>
    public SearchViewModel Search { get; }

    /// <summary>
    /// ViewModel for the QuickPaste toolbar.
    /// </summary>
    public QuickPasteToolbarViewModel QuickPasteToolbarViewModel { get; }

    /// <summary>
    /// Shared main menu ViewModel.
    /// </summary>
    public MainMenuViewModel MainMenu { get; }

    #endregion

    #region Window State

    [ObservableProperty]
    private string _title = "ClipMate";

    [ObservableProperty]
    private double _windowWidth = 1200;

    [ObservableProperty]
    private double _windowHeight = 800;

    /// <summary>
    /// The window's View > Visibility, set by the window once it exists.
    /// </summary>
    [ObservableProperty]
    private WindowVisibilityController? _windowVisibility;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>
    /// Total bytes across all loaded clips.
    /// </summary>
    [ObservableProperty]
    private long _totalBytes;

    /// <summary>
    /// Total character count across all loaded clips.
    /// </summary>
    [ObservableProperty]
    private long _totalChars;

    /// <summary>
    /// Total word count across all loaded clips.
    /// </summary>
    [ObservableProperty]
    private long _totalWords;

    /// <summary>
    /// Width of the currently selected image clip in pixels.
    /// </summary>
    [ObservableProperty]
    private int _imageWidth;

    /// <summary>
    /// Height of the currently selected image clip in pixels.
    /// </summary>
    [ObservableProperty]
    private int _imageHeight;

    /// <summary>
    /// Indicates whether an image clip is currently selected.
    /// </summary>
    [ObservableProperty]
    private bool _isImageSelected;

    /// <summary>
    /// Indicates whether image dimensions are being loaded for the selected clip.
    /// </summary>
    [ObservableProperty]
    private bool _isLoadingImage;

    /// <summary>
    /// Currently selected clip (cached for status bar updates).
    /// </summary>
    private Clip? _selectedClip;

    /// <summary>
    /// A status message kept until the user picks a clip or node (see <see cref="StatusUpdateEvent.KeepUntilUserSelects" />),
    /// or <c>null</c>.
    /// </summary>
    private string? _keptStatus;

    /// <summary>
    /// The database key for the currently selected clip.
    /// </summary>
    private string? _selectedClipDatabaseKey;

    /// <summary>
    /// Tracks whether the selected clip has been copied to the clipboard.
    /// </summary>
    private bool _clipboardCopied;

    [ObservableProperty]
    private double _leftPaneWidth = 250;

    [ObservableProperty]
    private double _rightPaneWidth = 400;

    [ObservableProperty]
    private bool _isDualClipListMode;

    [ObservableProperty]
    private double _primaryClipListHeight = 350;

    #endregion

    #region Messenger Event Handlers

    /// <summary>
    /// Handles ClipSelectedEvent to update status bar when a clip is selected.
    /// </summary>
    public void Receive(ClipSelectedEvent message)
    {
        _selectedClip = message.SelectedClip;
        _selectedClipDatabaseKey = message.DatabaseKey;
        if (message.IsUserSelection)
            _keptStatus = null;

        _clipboardCopied = false; // Reset clipboard status when clip changes

        // Reset image-related state
        IsImageSelected = _selectedClip?.Type == ClipType.Image;
        IsLoadingImage = IsImageSelected; // Show "Loading..." until dimensions arrive
        ImageWidth = 0;
        ImageHeight = 0;

        // Update statistics and message for the selected clip
        UpdateStatusBarStatistics(_selectedClip);
    }

    /// <summary>
    /// Handles ImageDimensionsLoadedEvent to update status bar when image dimensions are loaded.
    /// </summary>
    public void Receive(ImageDimensionsLoadedEvent message)
    {
        // Only update if this is for the currently selected clip
        if (_selectedClip?.Id != message.ClipId)
            return;

        ImageWidth = message.Width;
        ImageHeight = message.Height;
        IsLoadingImage = false;
    }

    /// <summary>
    /// Handles ClipboardCopiedEvent to update status bar when a clip is copied to the clipboard.
    /// </summary>
    public void Receive(ClipboardCopiedEvent message)
    {
        // Only update if this is the currently selected clip
        if (_selectedClip?.Id != message.Clip.Id)
            return;

        _clipboardCopied = true;
        UpdateStatusMessage(_selectedClip);
    }

    /// <summary>
    /// Handles ShortcutModeStatusMessage to update status bar during shortcut and QuickPick filtering.
    /// </summary>
    public void Receive(ShortcutModeStatusMessage message)
    {
        if (message is { IsActive: true, CharactersNeeded: > 0 })
        {
            StatusMessage = message.CharactersNeeded == 1
                ? "QuickPick: type 1 more character of a title."
                : $"QuickPick: type {message.CharactersNeeded} more characters of a title.";
        }
        else if (message.IsActive)
        {
            // Show shortcut mode status with filter and match count
            StatusMessage = $"({message.MatchCount}) All matches on '{message.Filter}' are retrieved and displayed.";
        }
        else
        {
            // Restore normal status message
            UpdateStatusMessage(_selectedClip);
        }
    }

    /// <summary>
    /// Handles StatusUpdateEvent from the ClipOperationsCoordinator to update the status bar.
    /// </summary>
    public void Receive(StatusUpdateEvent message)
    {
        _keptStatus = message.KeepUntilUserSelects ? message.Message : null;
        SetStatus(message.Message);
    }

    /// <summary>
    /// Handles ReloadClipsRequestedEvent to refresh the clip list after operations.
    /// </summary>
    public async void Receive(ReloadClipsRequestedEvent message) => await PrimaryClipList.RefreshAsync();

    /// <summary>
    /// Selects a template for clip merging.
    /// If a clip is currently selected, immediately applies the template to it.
    /// </summary>
    /// <param name="templateName">Template name, or null for "No Template".</param>
    public async void SelectTemplate(string? templateName)
    {
        try
        {
            await _templateService.SetActiveTemplateAsync(templateName);

            var statusMessage = string.IsNullOrWhiteSpace(templateName)
                ? "Template cleared"
                : $"Template selected: {templateName}";

            SetStatus(statusMessage);

            // Note: Template will be applied on next clipboard operation
            // No need to re-trigger clipboard set here
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to select template: {TemplateName}", templateName);
            SetStatus("Error selecting template");
        }
    }

    /// <summary>
    /// Resets the template sequence counter to 1.
    /// </summary>
    public void ResetTemplateSequence()
    {
        _templateService.ResetSequenceCounter();
        SetStatus("Template sequence reset to 1");
    }

    /// <summary>
    /// Disposes the view model and unregisters from messenger.
    /// </summary>
    public void Dispose() => _messenger.UnregisterAll(this);

    #endregion
}
