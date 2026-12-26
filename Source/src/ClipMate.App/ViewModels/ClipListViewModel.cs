using System.Collections.ObjectModel;
using System.Windows.Threading;
using ClipMate.App.Models;
using ClipMate.App.Services;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Networking;
using ClipMate.Core.Services;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Platform.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using ThrottleDebounce;
using Application = System.Windows.Application;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for the clip list pane (middle pane).
/// Displays clips in list or grid view, handles selection, and loading.
/// Implements IRecipient to receive ClipAddedEvent and CollectionNodeSelectedEvent messages via MVVM Toolkit
/// Messenger.
/// </summary>
public partial class ClipListViewModel : ObservableObject,
    IRecipient<ClipAddedEvent>,
    IRecipient<ClipContentUpdatedEvent>,
    IRecipient<ClipCacheExpiredMessage>,
    IRecipient<CollectionNodeSelectedEvent>,
    IRecipient<RemoteDatabaseNodeSelectedEvent>,
    IRecipient<RemoteSearchResultsSelectedEvent>,
    IRecipient<SearchResultsSelectedEvent>,
    IRecipient<QuickPasteNowEvent>,
    IRecipient<SelectNextClipEvent>,
    IRecipient<SelectPreviousClipEvent>,
    IRecipient<SelectClipRequestedEvent>,
    IRecipient<ShowAllClipsInChildrenRequestedEvent>,
    IRecipient<ClipsDeletedEvent>,
    IDisposable
{
    private readonly IClipService _clipService;
    private readonly ICurrentClipWriter _currentClipWriter;
    private readonly ICollectionService _collectionService;
    private readonly IDatabases _databases;
    private readonly RateLimitedFunc<bool> _debouncedClipSelection;
    private readonly IFolderService _folderService;
    private readonly ILogger<ClipListViewModel> _logger;
    private readonly IMessenger _messenger;
    private readonly PowerPasteStatus _powerPasteStatus;
    private readonly IQuickPasteService _quickPasteService;
    private readonly IRemoteDatabaseService _remoteDatabaseService;
    private ClipListScope? _currentScope;
    private CancellationTokenSource? _loadCts;

    // The activation of the collection node selected last
    private Task _activation = Task.CompletedTask;

    // Counts the views the user has picked (a collection, folder or Trash, a Remote Database node, search results): a
    // collection still being made active when a later view is picked is not shown, so it can't replace that view
    private int _viewSelectionGeneration;

    private readonly bool _followsActiveCollection;

    // Where the load in progress reads its next page: the clips its pages added, less those deleted since (a deletion
    // moves every later clip up one). Reading a clip twice is harmless, since clips shown are skipped; skipping one is not
    private int _loadOffset;
    private readonly HashSet<Guid> _pagedClipIds = [];

    // The search results shown, so a refresh shows them again: local ones are read again by ID, Remote ones are kept
    // as the Peer returned them
    private IReadOnlyList<Guid>? _shownSearchClipIds;
    private RemoteSearchResultsSelectedEvent? _shownRemoteSearch;

    /// <summary>
    /// Indicates whether the current view accepts new clips from clipboard capture.
    /// False for virtual collections (search results, deleted clips, etc.) that show fixed/filtered content.
    /// </summary>
    [ObservableProperty]
    private bool _acceptsNewClips = true;

    [ObservableProperty]
    private ClipCollection _clips = [];

    [ObservableProperty]
    private Guid? _currentCollectionId;

    [ObservableProperty]
    private string? _currentDatabaseKey;

    [ObservableProperty]
    private Guid? _currentFolderId;

    [ObservableProperty]
    private bool _isGridView;

    [ObservableProperty]
    private bool _isListView = true;

    [ObservableProperty]
    private bool _isLoading;

    /// <summary>
    /// Whether the list shows clips of a Remote Database, for Copy to local (its clips are copied, never moved). Never
    /// checked to refuse a change; that is <see cref="IsReadOnly" />.
    /// </summary>
    [ObservableProperty]
    private bool _isRemoteDatabase;

    /// <summary>
    /// Whether the list shows a Database nothing may be written to (every Remote Database, and a local one with
    /// Read Only set): nothing in this view may
    /// modify, move, rename or delete its clips, and it never receives captures.
    /// </summary>
    [ObservableProperty]
    private bool _isReadOnly;

    /// <summary>
    /// Whether commands, hotkeys and QuickPaste act on this list. Set by <see cref="ClipLists" />. Only the list in use
    /// shows its clip in the preview and puts it on the clipboard.
    /// </summary>
    [ObservableProperty]
    private bool _isInUse = true;

    /// <summary>
    /// Whether the user is in this list with the keyboard. Set by the control that shows it.
    /// </summary>
    public bool HasKeyboardFocus { get; set; }

    /// <summary>
    /// How far a list loading page by page has got, for the status bar ("Loading clips… 2,200 of 9,000"); <c>null</c>
    /// when no load is in progress or the whole list came in its first page.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLoadProgress))]
    private string? _loadProgressMessage;

    /// <summary>
    /// Whether the status bar shows <see cref="LoadProgressMessage" /> and its progress bar.
    /// </summary>
    public bool ShowsLoadProgress => LoadProgressMessage != null;

    /// <summary>
    /// The share of the list loaded so far (0-100) while <see cref="LoadProgressMessage" /> is set; 0 otherwise.
    /// </summary>
    [ObservableProperty]
    private int _loadProgressPercent;

    /// <summary>
    /// Shown above the list: why a Database's clips could not be loaded (file missing, Peer offline, timeout), or how many
    /// of a remote search's matches are shown; <c>null</c> when there is nothing to report.
    /// </summary>
    [ObservableProperty]
    private string? _remoteStatusMessage;

    /// <summary>
    /// Whether the list shows a Search Results node (local or Remote), whose clips each carry their
    /// <see cref="Clip.CollectionDisplay" /> for the Collection column.
    /// </summary>
    [ObservableProperty]
    private bool _showsSearchResults;


    /// <summary>
    /// How the list is sorted, or null for the order the clips came in. A collection keeps what the user picks.
    /// </summary>
    [ObservableProperty]
    private ClipListSort? _sort;

    // The sort being set is the one the shown collection already has
    private bool _isShowingStoredSort;

    // The save of the sort picked last; the next one waits for it, so the last pick is the one kept
    private Task _sortSave = Task.CompletedTask;

    [ObservableProperty]
    private Clip? _selectedClip;

    [ObservableProperty]
    private ObservableCollection<Clip> _selectedClips = [];

    private CancellationTokenSource? _setClipboardCts;

    /// <summary>
    /// Collection of clips representing shortcuts (displayed in shortcuts grid during shortcut mode).
    /// </summary>
    [ObservableProperty]
    private ObservableCollection<Clip> _shortcutClips = [];

    /// <summary>
    /// The clip whose selection must not copy it to the clipboard: one just captured (the source application's own,
    /// complete data is already there) or one selected while a list loads. Kept until a different clip is selected,
    /// because selection is handled after a debounce and may be reported more than once. A flag reset right after
    /// setting <see cref="SelectedClip" /> was always clear by then, so every capture replaced the clipboard.
    /// </summary>
    private Guid? _clipNotToCopyOnSelection;

    // The user picked a clip while Power Paste is on, and the pick has not been handled yet. See SelectClipWithoutCopying.
    private bool _isPickPendingDuringPowerPaste;

    public ClipListViewModel(ICollectionService collectionService,
        IFolderService folderService,
        IClipService clipService,
        ICurrentClipWriter currentClipWriter,
        IQuickPasteService quickPasteService,
        PowerPasteStatus powerPasteStatus,
        IDatabases databases,
        IRemoteDatabaseService remoteDatabaseService,
        IMessenger messenger,
        ILogger<ClipListViewModel> logger)
        : this(collectionService, folderService, clipService, currentClipWriter, quickPasteService, powerPasteStatus, databases, remoteDatabaseService, messenger,
            logger, true)
    {
    }

    /// <summary>
    /// Creates a clip list.
    /// </summary>
    /// <param name="followsActiveCollection">
    /// Whether the list shows what is selected in the collection tree, and makes it the active collection.
    /// </param>
    protected ClipListViewModel(ICollectionService collectionService,
        IFolderService folderService,
        IClipService clipService,
        ICurrentClipWriter currentClipWriter,
        IQuickPasteService quickPasteService,
        PowerPasteStatus powerPasteStatus,
        IDatabases databases,
        IRemoteDatabaseService remoteDatabaseService,
        IMessenger messenger,
        ILogger<ClipListViewModel> logger,
        bool followsActiveCollection)
    {
        _followsActiveCollection = followsActiveCollection;
        _collectionService = collectionService ?? throw new ArgumentNullException(nameof(collectionService));
        _folderService = folderService ?? throw new ArgumentNullException(nameof(folderService));
        _clipService = clipService ?? throw new ArgumentNullException(nameof(clipService));
        _currentClipWriter = currentClipWriter ?? throw new ArgumentNullException(nameof(currentClipWriter));
        _quickPasteService = quickPasteService ?? throw new ArgumentNullException(nameof(quickPasteService));
        _powerPasteStatus = powerPasteStatus ?? throw new ArgumentNullException(nameof(powerPasteStatus));
        _databases = databases ?? throw new ArgumentNullException(nameof(databases));
        _remoteDatabaseService = remoteDatabaseService ?? throw new ArgumentNullException(nameof(remoteDatabaseService));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Initialize debouncer with 400ms delay to prevent clipboard contention during rapid navigation
        // Increased from 150ms to allow clipboard operations to complete before next selection
        // Wrapped as a Func because ThrottleDebounce 3.0.0's Action overloads throw RuntimeBinderException on execution
        _debouncedClipSelection = Debouncer.Debounce(() =>
        {
            ProcessClipSelection();
            return true;
        }, TimeSpan.FromMilliseconds(400));

        // Register this ViewModel as a recipient for clipboard and selection events
        // The messenger will automatically handle weak references and cleanup
        _messenger.Register<ClipAddedEvent>(this);
        _messenger.Register<ClipContentUpdatedEvent>(this);
        _messenger.Register<ClipCacheExpiredMessage>(this);
        _messenger.Register<QuickPasteNowEvent>(this);
        _messenger.Register<SelectNextClipEvent>(this);
        _messenger.Register<SelectPreviousClipEvent>(this);
        _messenger.Register<SelectClipRequestedEvent>(this);
        _messenger.Register<ClipsDeletedEvent>(this);
        if (followsActiveCollection)
        {
            _messenger.Register<CollectionNodeSelectedEvent>(this);
            _messenger.Register<RemoteDatabaseNodeSelectedEvent>(this);
            _messenger.Register<RemoteSearchResultsSelectedEvent>(this);
            _messenger.Register<SearchResultsSelectedEvent>(this);
            _messenger.Register<ShowAllClipsInChildrenRequestedEvent>(this);
        }

        // The Peer of an open Remote Database view says when that collection changed
        _remoteDatabaseService.RemoteCollectionChanged += OnRemoteCollectionChanged;

        // Read Only can be turned on or off for the Database shown
        _databases.Changed += OnDatabasesChanged;
    }

    /// <summary>
    /// Disposes the view model and unregisters from messenger.
    /// </summary>
    public void Dispose()
    {
        _messenger.UnregisterAll(this);
        _remoteDatabaseService.RemoteCollectionChanged -= OnRemoteCollectionChanged;
        _databases.Changed -= OnDatabasesChanged;
        _debouncedClipSelection?.Dispose();
        _loadCts?.Cancel();
    }

    /// <summary>
    /// Receives ClipAddedEvent messages from the messenger.
    /// This method is called automatically by the messenger when a ClipAddedEvent is sent.
    /// </summary>
    public void Receive(ClipAddedEvent message)
    {
        // Ensure we're on the UI thread
        UiThread.Run(() =>
        {
            // Set the database key if not already set (handles clips arriving before collection selection)
            if (string.IsNullOrEmpty(CurrentDatabaseKey) && _followsActiveCollection)
            {
                CurrentDatabaseKey = message.DatabaseKey;
                _logger.LogInformation("[ClipListViewModel] CurrentDatabaseKey set from ClipAddedEvent: {DatabaseKey}", message.DatabaseKey);
            }

            // Check if this clip should be displayed in the current view. Collection IDs repeat across Databases
            var shouldDisplay = string.Equals(CurrentDatabaseKey, message.DatabaseKey, StringComparison.OrdinalIgnoreCase) && ShouldDisplayClip(message.Clip, message.CollectionId, message.FolderId);

            if (!shouldDisplay)
                return;

            _clipService.ShowLockState([message.Clip]);

            // Check if clip already exists in the collection (duplicate handling)
            var existingClip = Clips.FirstOrDefault(p => p.Id == message.Clip.Id);
            var (selectedClip, selectedClips) = (SelectedClip, SelectedClips.ToList());

            if (existingClip != null)
            {
                // Duplicate - update existing clip's timestamp to bring it to the top
                // Remove and re-add at the top
                Clips.Remove(existingClip);
                Clips.Insert(0, message.Clip);
            }
            else
            {
                // New clip - add to the top of the list
                Clips.Insert(0, message.Clip);

                // Optional: Limit list size to prevent memory issues
                const int maxClips = 10000;
                while (Clips.Count > maxClips)
                    Clips.RemoveAt(Clips.Count - 1);
            }

            // Auto-select the new clip without copying it back: the clipboard already holds what the source offered
            if (_followsActiveCollection)
                SetSelectedClipWithoutClipboardOperation(message.Clip);
            else if (existingClip != null)
                KeepSelection(selectedClip, selectedClips, existingClip, message.Clip);
        });
    }

    /// <summary>
    /// Selects what was selected before a clip in the list was replaced by its newer copy.
    /// </summary>
    private void KeepSelection(Clip? selectedClip, List<Clip> selectedClips, Clip old, Clip replacement)
    {
        if (selectedClip != old && !selectedClips.Contains(old))
            return;

        var clip = selectedClip == old ? replacement : selectedClip;
        _clipNotToCopyOnSelection = clip?.Id;
        SelectedClip = clip;
        SelectedClips.Clear();
        foreach (var item in selectedClips)
            SelectedClips.Add(item == old ? replacement : item);
    }

    /// <summary>
    /// Receives ClipCacheExpiredMessage when an unlocked clip was locked again, and shows it as locked.
    /// </summary>
    public void Receive(ClipCacheExpiredMessage message)
    {
        _logger.LogInformation("ClipCacheExpiredMessage received for clip {ClipId}", message.ClipId);

        UiThread.Run(() =>
        {
            var clip = Clips.FirstOrDefault(p => p.Id == message.ClipId);
            if (clip == null)
            {
                _logger.LogDebug("Clip {ClipId} not found in current view, ignoring cache expiration", message.ClipId);
                return;
            }

            _clipService.ShowLockState([clip]);

            // Refreshes the row
            _messenger.Send(new ClipUpdatedMessage(clip.Id, clip.Title));
        });
    }

    /// <summary>
    /// Receives ClipContentUpdatedEvent when an existing clip's content changed in place
    /// (e.g. Auto-Append mode merging a new capture into the growing clip). Updates the same
    /// clip object instance bound to the grid, then requests a row refresh.
    /// </summary>
    public void Receive(ClipContentUpdatedEvent message)
    {
        Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var clip = Clips.FirstOrDefault(p => p.Id == message.ClipId);
            if (clip == null)
                return;

            clip.TextContent = message.TextContent;
            clip.Title = message.Title;
            clip.Size = message.Size;

            _messenger.Send(new ClipUpdatedMessage(clip.Id, clip.Title));
        });
    }

    /// <summary>
    /// Receives ClipsDeletedEvent when clips have been deleted.
    /// Removes the deleted clips from the collection without reloading.
    /// </summary>
    public void Receive(ClipsDeletedEvent message)
    {
        if (message.DatabaseKey != null && !string.Equals(message.DatabaseKey, CurrentDatabaseKey, StringComparison.OrdinalIgnoreCase))
            return;

        UiThread.Run(() =>
        {
            foreach (var item in message.DeletedClipIds)
            {
                var clipToRemove = Clips.FirstOrDefault(p => p.Id == item);
                if (clipToRemove == null)
                    continue;

                Clips.Remove(clipToRemove);
                SelectedClips.Remove(clipToRemove);

                // A clip a page of the load in progress added: the clips not loaded yet each moved up one
                if (_pagedClipIds.Remove(item))
                    _loadOffset--;

                // If the deleted clip was selected, clear selection
                if (SelectedClip?.Id != item)
                    continue;

                if (IsInUse)
                    SelectedClip = GetClipsAsShown().FirstOrDefault();
                else
                    SetSelectedClipWithoutClipboardOperation(SelectedClips.FirstOrDefault() ?? GetClipsAsShown().FirstOrDefault());
            }

            // Once the grid, which selects nothing after its selected row was removed, has said so. The next command then
            // acts on the clip that is highlighted
            UiThread.Queue(() =>
            {
                if (SelectedClips.Count == 0 && SelectedClip != null)
                    SelectedClips.Add(SelectedClip);
            }, DispatcherPriority.Background);

            _logger.LogInformation("Removed {Count} clip(s) from UI collection", message.DeletedClipIds.Count);
        });
    }

    /// <summary>
    /// The clips asked for in the first page of a list, shown as soon as they arrive.
    /// </summary>
    public const int FirstPageSize = 200;

    /// <summary>
    /// The clips asked for in each page after the first.
    /// </summary>
    public const int PageSize = 2_000;

    /// <summary>
    /// Receives RemoteDatabaseNodeSelectedEvent when a node in a Remote Database is selected: loads the clips of the
    /// selected collection or folder from the Peer, page by page, as a read-only list. Leaves the active collection
    /// alone, so the Remote Database never becomes the capture target.
    /// </summary>
    public async void Receive(RemoteDatabaseNodeSelectedEvent message)
    {
        _logger.LogInformation("RemoteDatabaseNodeSelectedEvent received: RemoteDatabase={RemoteDatabase}, CollectionId={CollectionId}",
            message.Address, message.CollectionId);

        try
        {
            var databaseKey = RemoteDatabaseKey.From(message.Address);
            if (message.CollectionId is { } collectionId)
            {
                await LoadAsync(databaseKey, message.FolderId is { } folderId
                    ? new ClipListScope.Folder(collectionId, folderId)
                    : new ClipListScope.Collection(collectionId));
            }
            else
            {
                // The Remote Database node itself lists no clips
                SupersedeViewSelection();
                CancelLoad();
                BeginView(databaseKey, null, null);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to show Remote Database {RemoteDatabase}", message.Address);
        }
    }

    /// <summary>
    /// Receives RemoteSearchResultsSelectedEvent when a Remote Database's Search Results node is selected: shows the
    /// Remote Search results cached on this Device, read-only, and how many of the matches the Peer returned. Leaves the
    /// active collection alone.
    /// </summary>
    public async void Receive(RemoteSearchResultsSelectedEvent message)
    {
        _logger.LogInformation("RemoteSearchResultsSelectedEvent received: RemoteDatabase={RemoteDatabase}, Count={Count}, TotalMatches={TotalMatches}",
            message.Address, message.Result.Clips.Count, message.Result.TotalMatches);

        SupersedeViewSelection();
        ShowStoredSort(null);
        await ShowRemoteSearchResultsAsync(message);
    }

    private async Task ShowRemoteSearchResultsAsync(RemoteSearchResultsSelectedEvent message)
    {
        using var load = new CancellationTokenSource();
        try
        {
            CancelLoad();
            var database = BeginView(RemoteDatabaseKey.From(message.Address), null, null);
            ShowsSearchResults = true;
            _shownRemoteSearch = message;
            _loadCts = load;
            _clipService.ShowLockState(message.Result.Clips);
            foreach (var item in message.Result.Clips)
                Clips.Add(item);

            SetSelectedClipWithoutClipboardOperation(GetClipsAsShown().FirstOrDefault());
            if (message.Result.IsTruncated)
                RemoteStatusMessage = $"Showing {message.Result.Clips.Count:N0} of {message.Result.TotalMatches:N0} matches";

            // The matches show at once; the Collection column fills in when the Peer's tree arrives
            await NameCollectionsAsync(database, message.Result.Clips, load.Token);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to show the Remote Search results of {RemoteDatabase}", message.Address);
        }
        finally
        {
            if (ReferenceEquals(_loadCts, load))
                _loadCts = null;
        }
    }

    /// <summary>
    /// Shows the clips of <paramref name="scope" /> in the Database that <paramref name="databaseKey" /> names, local or
    /// remote, fetched page by page: the first page appears as soon as it arrives and the rest are appended while the
    /// user works. Selecting another node cancels the load. A Database that cannot be read (its file is missing, its Peer
    /// is offline or too slow) ends the load with <see cref="RemoteStatusMessage" /> set, never a hang. Must be called on
    /// the UI thread.
    /// </summary>
    public Task LoadAsync(string databaseKey, ClipListScope scope, CancellationToken cancellationToken = default)
    {
        SupersedeViewSelection();
        return LoadAsync(databaseKey, scope, null, cancellationToken);
    }

    /// <summary>
    /// Records that the user picked another view, so a collection still being made active is not shown over it.
    /// </summary>
    /// <returns>The generation of the view picked.</returns>
    private int SupersedeViewSelection() => ++_viewSelectionGeneration;

    /// <summary>
    /// Re-fetches the open Remote Database view when its Peer reports that the collection or folder it shows changed
    /// (live change notifications). Raised on a background thread.
    /// </summary>
    private void OnRemoteCollectionChanged(object? sender, RemoteCollectionChangedEventArgs e)
    {
        UiThread.Run(() => _ = ReloadChangedRemoteViewAsync(e));
    }

    private void OnDatabasesChanged(object? sender, EventArgs e) => UiThread.Run(UpdateIsReadOnly);

    private void UpdateIsReadOnly()
    {
        if (CurrentDatabaseKey == null)
            return;

        try
        {
            var isReadOnly = _databases.Get(CurrentDatabaseKey).IsReadOnly;
            if (isReadOnly == IsReadOnly)
                return;

            _logger.LogInformation("Database {DatabaseKey} is now {State}", CurrentDatabaseKey, isReadOnly ? "read-only" : "writable");
            IsReadOnly = isReadOnly;
            if (_currentScope != null)
                _ = RefreshAsync();
        }
        catch (DatabaseUnavailableException)
        {
            // Removed or no longer shared: the view keeps what it shows until another one is picked
        }
    }

    private async Task ReloadChangedRemoteViewAsync(RemoteCollectionChangedEventArgs change)
    {
        try
        {
            if (_currentScope == null || CurrentCollectionId is not { } collectionId || CurrentDatabaseKey == null ||
                CurrentDatabaseKey != RemoteDatabaseKey.From(change.Address) || change.CollectionId != (CurrentFolderId ?? collectionId))
                return;

            _logger.LogDebug("Remote collection {CollectionId} of {RemoteDatabase} changed; re-fetching", change.CollectionId, change.Address);
            await LoadAsync(CurrentDatabaseKey, _currentScope, SelectedClip?.Id, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to re-fetch changed Remote Database collection {CollectionId}", change.CollectionId);
        }
    }

    private async Task LoadAsync(string databaseKey, ClipListScope scope, Guid? reselectClipId, CancellationToken cancellationToken)
    {
        CancelLoad();
        var isSameView = databaseKey == CurrentDatabaseKey && scope == _currentScope;
        var (collectionId, folderId) = scope switch
        {
            ClipListScope.Collection collection => (collection.CollectionId, (Guid?)null),
            ClipListScope.Folder folder => (folder.CollectionId, folder.FolderId),
            var _ => ((Guid?)null, (Guid?)null),
        };

        var database = BeginView(databaseKey, collectionId, folderId);
        _currentScope = scope;
        using var load = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _loadCts = load;
        var token = load.Token;

        IsLoading = true;
        try
        {
            if (database == null)
                return;

            AcceptsNewClips = await AcceptsNewClipsAsync(database, scope, token);
            if (!isSameView)
            {
                var sort = await GetStoredSortAsync(database, folderId ?? collectionId, token);
                token.ThrowIfCancellationRequested();
                ShowStoredSort(sort);
            }

            _loadOffset = 0;
            _pagedClipIds.Clear();
            var firstPage = true;
            var total = 0;
            while (true)
            {
                var offset = _loadOffset;
                var page = await database.GetClipPageAsync(scope, offset, firstPage ? FirstPageSize : PageSize, token);
                token.ThrowIfCancellationRequested();

                // Clips shown were deleted while this page was on its way, so it may have been read after the clips
                // following them moved up, skipping some: it is read again from where the list now is
                if (_loadOffset != offset)
                    continue;

                // Only the first page counts the whole list
                if (firstPage)
                    total = page.TotalCount;

                // A clip captured while loading is already at the top, and pushes the clips after it one page later
                var shown = Clips.Select(p => p.Id).ToHashSet();
                _clipService.ShowLockState(page.Clips);
                Clips.AddRange(page.Clips.Where(p => !shown.Contains(p.Id)));
                _pagedClipIds.UnionWith(page.Clips.Select(p => p.Id));
                _loadOffset += page.Clips.Count;

                // A re-fetch keeps the clip that was selected, wherever it now is
                if (reselectClipId is { } clipId && page.Clips.FirstOrDefault(p => p.Id == clipId) is { } reselect)
                {
                    SetSelectedClipWithoutClipboardOperation(reselect);
                    reselectClipId = null;
                }
                else if (firstPage && reselectClipId == null)
                    SetSelectedClipWithoutClipboardOperation(GetClipsAsShown().FirstOrDefault());

                firstPage = false;
                if (!page.HasMore)
                    break;

                ShowLoadProgress(_loadOffset, total);
            }

            if (reselectClipId != null)
                SetSelectedClipWithoutClipboardOperation(GetClipsAsShown().FirstOrDefault());

            _logger.LogInformation("Loaded {Count} clips from Database {DatabaseKey}", Clips.Count, databaseKey);
        }
        catch (OperationCanceledException)
        {
            // Another node was selected, or the view went away
        }
        catch (DatabaseUnavailableException ex)
        {
            if (!token.IsCancellationRequested)
                RemoteStatusMessage = ex.Message;

            _logger.LogInformation("Could not load the clips of Database {DatabaseKey}: {Reason}", databaseKey, ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading the clips of Database {DatabaseKey}", databaseKey);
        }
        finally
        {
            if (ReferenceEquals(_loadCts, load))
            {
                IsLoading = false;
                ClearLoadProgress();
                _loadCts = null;
            }
        }
    }

    /// <summary>
    /// The clips in the order the list shows them, which its sorting can make another than <see cref="Clips" /> has.
    /// </summary>
    private IReadOnlyList<Clip> GetClipsAsShown() => Sort?.Order(Clips) ?? Clips;

    private void ShowStoredSort(ClipListSort? sort)
    {
        _isShowingStoredSort = true;
        try
        {
            Sort = sort;
        }
        finally
        {
            _isShowingStoredSort = false;
        }
    }

    /// <summary>
    /// How the user last sorted a collection or folder of a local Database. The Trash and Remote Databases are shown in
    /// the order they come in.
    /// </summary>
    private async Task<ClipListSort?> GetStoredSortAsync(IDatabase database, Guid? collectionId, CancellationToken cancellationToken)
    {
        if (database.Remote != null || collectionId is not { } id)
            return null;

        try
        {
            return await _collectionService.GetSortAsync(database.Key, id, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to read how collection {CollectionId} is sorted", id);
            return null;
        }
    }

    partial void OnSortChanged(ClipListSort? value)
    {
        if (_isShowingStoredSort || value == null || IsReadOnly || _currentScope == null || CurrentDatabaseKey is not { } databaseKey ||
            (CurrentFolderId ?? CurrentCollectionId) is not { } collectionId)
            return;

        _sortSave = SaveSortAsync(_sortSave, databaseKey, collectionId, value);
    }

    private async Task SaveSortAsync(Task previous, string databaseKey, Guid collectionId, ClipListSort sort)
    {
        try
        {
            await previous;
            await _collectionService.SetSortAsync(databaseKey, collectionId, sort);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save how collection {CollectionId} is sorted", collectionId);
        }
    }

    private void ShowLoadProgress(int loaded, int total)
    {
        LoadProgressMessage = $"Loading clips… {loaded:N0} of {total:N0}";
        LoadProgressPercent = total > 0 ? Math.Clamp(loaded * 100 / total, 0, 100) : 0;
    }

    private void ClearLoadProgress()
    {
        LoadProgressMessage = null;
        LoadProgressPercent = 0;
    }

    /// <summary>
    /// Whether clips captured while <paramref name="scope" /> is shown belong in it: not in a read-only Database, the
    /// Trash, or a Smart or SQL-based collection, which show what their query finds.
    /// </summary>
    private static async Task<bool> AcceptsNewClipsAsync(IDatabase database, ClipListScope scope, CancellationToken cancellationToken)
    {
        if (database.IsReadOnly || scope is ClipListScope.Trash)
            return false;

        if (scope is not ClipListScope.Collection { IncludeFolders: false } collection)
            return true;

        var tree = await database.GetTreeAsync(cancellationToken);
        return tree.FirstOrDefault(p => p.Id == collection.CollectionId)?.Kind is not (CollectionEntryKind.Smart or CollectionEntryKind.SqlBased);
    }

    /// <summary>
    /// Switches the list to a view of a Database, never showing the previous clips as if they were this one's. A
    /// read-only (Remote) Database's view never accepts new clips.
    /// </summary>
    /// <returns>The Database, or <c>null</c> if it cannot be found (its reason is in <see cref="RemoteStatusMessage" />).</returns>
    private IDatabase? BeginView(string databaseKey, Guid? collectionId, Guid? folderId)
    {
        RemoteStatusMessage = null;
        CurrentDatabaseKey = databaseKey;
        CurrentCollectionId = collectionId;
        CurrentFolderId = folderId;
        _currentScope = null;
        _shownSearchClipIds = null;
        _shownRemoteSearch = null;
        ShowsSearchResults = false;
        SelectedClip = null;
        SelectedClips.Clear();
        Clips.Clear();

        try
        {
            var database = _databases.Get(databaseKey);
            IsReadOnly = database.IsReadOnly;
            IsRemoteDatabase = database.Remote != null;
            AcceptsNewClips = !database.IsReadOnly;
            return database;
        }
        catch (DatabaseUnavailableException ex)
        {
            IsReadOnly = false;
            IsRemoteDatabase = false;
            AcceptsNewClips = false;
            RemoteStatusMessage = ex.Message;
            return null;
        }
    }

    private void CancelLoad()
    {
        var previous = _loadCts;
        if (previous == null)
            return;

        _loadCts = null;
        previous.Cancel();
        IsLoading = false;
        ClearLoadProgress();
    }

    /// <summary>
    /// Receives CollectionNodeSelectedEvent messages from the messenger (see <see cref="ShowCollectionNodeAsync" />).
    /// </summary>
    public async void Receive(CollectionNodeSelectedEvent message) => await ShowCollectionNodeAsync(message);

    /// <summary>
    /// Makes the selected collection or folder the target of new captures, then shows its clips (the Trash is shown
    /// without changing the capture target). A view selected while it is being made active shows instead. Must be called
    /// on the UI thread; never throws.
    /// </summary>
    public async Task ShowCollectionNodeAsync(CollectionNodeSelectedEvent message)
    {
        _logger.LogInformation("CollectionNodeSelectedEvent received: DatabaseKey={DatabaseKey}, CollectionId={CollectionId}, FolderId={FolderId}, IsTrashcan={IsTrashcan}",
            message.DatabaseKey, message.CollectionId, message.FolderId, message.IsTrashcan);

        // Selecting another node stops the load in progress at once, before this node is made active
        var selection = SupersedeViewSelection();
        CancelLoad();

        try
        {
            // Set the active collection and folder for new clipboard captures
            // Skip this for virtual collections like Trashcan (they don't receive new clips)
            if (!message.IsTrashcan)
            {
                var activation = ActivateAsync(_activation, message);
                _activation = activation;
                await activation;

                // A view picked meanwhile shows instead; a collection or folder among them was made active after this one
                if (selection != _viewSelectionGeneration)
                {
                    _logger.LogDebug("Collection {CollectionId} of Database {DatabaseKey} not shown: another view was picked while it was being made active",
                        message.CollectionId, message.DatabaseKey);
                    return;
                }

                _logger.LogInformation("Active collection and folder updated for new clipboard captures");
            }

            ClipListScope scope = message switch
            {
                { IsTrashcan: true } => new ClipListScope.Trash(),
                { FolderId: { } folderId } => new ClipListScope.Folder(message.CollectionId, folderId),
                var _ => new ClipListScope.Collection(message.CollectionId),
            };

            await LoadAsync(message.DatabaseKey, scope);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to show collection {CollectionId} of Database {DatabaseKey}", message.CollectionId, message.DatabaseKey);
        }
    }

    /// <summary>
    /// Makes the selected collection and folder the target of new captures once the previous selection's activation
    /// has finished, so the active collection is always the node selected last. The collection service reads the
    /// Database off the UI thread.
    /// </summary>
    private async Task ActivateAsync(Task previous, CollectionNodeSelectedEvent message)
    {
        try
        {
            await previous;
        }
        catch (Exception)
        {
            // The previous selection logged its own failure
        }

        await _collectionService.SetActiveAsync(message.CollectionId, message.DatabaseKey);
        await _folderService.SetActiveAsync(message.FolderId);
    }

    /// <summary>
    /// Receives QuickPasteNowEvent messages from the QuickPaste toolbar.
    /// This pastes the currently selected clip using QuickPaste.
    /// </summary>
    public async void Receive(QuickPasteNowEvent message)
    {
        if (!IsInUse)
            return;

        if (SelectedClip == null)
        {
            _logger.LogWarning("QuickPasteNow triggered but no clip is selected");

            return;
        }

        _logger.LogInformation("QuickPasteNow received, pasting clip: {ClipId}", SelectedClip.Id);

        try
        {
            if (string.IsNullOrEmpty(CurrentDatabaseKey))
                return;

            // QuickPaste loads the clip's content itself; the list row has only its metadata
            await _quickPasteService.PasteClipAsync(CurrentDatabaseKey, SelectedClip);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to paste clip via QuickPaste: {ClipId}", SelectedClip.Id);
        }
    }

    /// <summary>
    /// Receives SearchResultsSelectedEvent when search results are selected in the collection tree.
    /// Loads the specific clips that match the search query.
    /// </summary>
    public async void Receive(SearchResultsSelectedEvent message)
    {
        _logger.LogInformation("SearchResultsSelectedEvent received: DatabaseKey={DatabaseKey}, Query={Query}, ClipCount={Count}",
            message.DatabaseKey, message.Query, message.ClipIds.Count);

        _logger.LogInformation("Clip IDs to load: {ClipIds}", string.Join(", ", message.ClipIds.Take(10)));

        // Load clips by the specific IDs from search results
        await LoadClipsByIdsAsync(message.ClipIds, message.DatabaseKey);
    }

    /// <summary>
    /// Handles SelectNextClipEvent by moving selection to the next clip in the list.
    /// </summary>
    public void Receive(SelectNextClipEvent message)
    {
        if (!IsInUse)
            return;

        UiThread.Run(() =>
        {
            if (Clips.Count == 0)
            {
                _logger.LogDebug("Scroll {Direction} ignored: the clip list is empty", "Next");
                return;
            }

            var clips = GetClipsAsShown().ToList();
            var currentIndex = SelectedClip is not null
                ? clips.IndexOf(SelectedClip)
                : -1;

            MoveTo(clips[(currentIndex + 1) % clips.Count], message.FromHotkey);
        });
    }

    /// <summary>
    /// Handles SelectPreviousClipEvent by moving selection to the previous clip in the list.
    /// </summary>
    public void Receive(SelectPreviousClipEvent message)
    {
        if (!IsInUse)
            return;

        UiThread.Run(() =>
        {
            if (Clips.Count == 0)
            {
                _logger.LogDebug("Scroll {Direction} ignored: the clip list is empty", "Previous");
                return;
            }

            var clips = GetClipsAsShown().ToList();
            var currentIndex = SelectedClip is not null
                ? clips.IndexOf(SelectedClip)
                : -1;

            var previousIndex = currentIndex <= 0
                ? clips.Count - 1
                : currentIndex - 1;

            MoveTo(clips[previousIndex], message.FromHotkey);
        });
    }

    /// <summary>
    /// Moves the selection to <paramref name="clip" /> for Scroll Next / Previous, announcing it when a hotkey asked, so
    /// the hotkey navigation popup can show it.
    /// </summary>
    private void MoveTo(Clip clip, bool fromHotkey)
    {
        // In a one-clip list the press stays where it is: nothing to announce
        if (clip == SelectedClip)
        {
            _logger.LogDebug("Scroll ignored: already on the only clip {ClipId}", clip.Id);
            return;
        }

        SelectedClip = clip;

        // Keep the grid's highlighted/selected row in sync with the navigated-to clip.
        // SelectedClip alone drives clipboard "flip" logic; SelectedClips is what the
        // DevExpress grid's row highlight is actually bound to (see GridControlSelectionSync).
        SelectedClips.Clear();
        SelectedClips.Add(clip);

        if (fromHotkey)
            _messenger.Send(new ClipReachedByHotkeyEvent(clip, CurrentDatabaseKey));
    }

    /// <summary>
    /// Receives ShowAllClipsInChildrenRequestedEvent when user requests to see all clips in a collection and its child
    /// folders.
    /// Loads clips recursively from the collection and all subfolders.
    /// </summary>
    public async void Receive(ShowAllClipsInChildrenRequestedEvent message)
    {
        _logger.LogInformation("ShowAllClipsInChildrenRequestedEvent received: CollectionId={CollectionId}, DatabaseKey={DatabaseKey}",
            message.CollectionId, message.DatabaseKey);

        await LoadAsync(message.DatabaseKey, new ClipListScope.Collection(message.CollectionId, IncludeFolders: true));
    }

    /// <summary>
    /// Sets the SelectedClip property while temporarily suppressing clipboard operations.
    /// Use this during initial load/navigation to prevent unwanted clipboard side effects.
    /// With several rows selected only the current clip moves, so a Power Paste restart in the other direction still sees
    /// the whole sequence; with one or none, the selection moves with it, so commands act on the clip shown.
    /// </summary>
    private void SetSelectedClipWithoutClipboardOperation(Clip? clip)
    {
        _clipNotToCopyOnSelection = clip?.Id;
        SelectedClip = clip;

        if (SelectedClips.Count > 1)
            return;

        SelectedClips.Clear();
        if (clip != null)
            SelectedClips.Add(clip);
    }

    /// <summary>
    /// Selects a clip of the list without copying it to the clipboard or treating it as the user's pick, as Power Paste
    /// does to show the clip waiting to be pasted. Does nothing if the clip is not in the list, or while a pick made during
    /// Power Paste waits to be handled: replacing the selection would lose the pick, and Power Paste follows it when it is
    /// handled.
    /// </summary>
    public void SelectClipWithoutCopying(Guid clipId)
    {
        var clip = Clips.FirstOrDefault(p => p.Id == clipId);
        if (clip == null || clip == SelectedClip || _isPickPendingDuringPowerPaste)
            return;

        SetSelectedClipWithoutClipboardOperation(clip);
    }

    /// <summary>
    /// Selects the clip asked for without copying it (see <see cref="SelectClipWithoutCopying" />).
    /// </summary>
    public void Receive(SelectClipRequestedEvent message)
    {
        if (IsInUse)
            UiThread.Run(() => SelectClipWithoutCopying(message.ClipId));
    }

    /// <summary>
    /// Says again which clip is selected, now that this list is in use, without copying it.
    /// </summary>
    public void AnnounceSelection() => _messenger.Send(new ClipSelectedEvent(SelectedClip, CurrentDatabaseKey, false) { KeepsLocked = true });

    /// <summary>
    /// Takes the selected clip as picked by the user, who came to this list from the other one: it goes on the clipboard,
    /// even though the selection didn't change.
    /// </summary>
    public void PickAgain()
    {
        if (SelectedClip == null)
            return;

        _clipNotToCopyOnSelection = null;
        _isPickPendingDuringPowerPaste = _powerPasteStatus.IsActive;
        _debouncedClipSelection.Invoke();
    }

    partial void OnSelectedClipChanged(Clip? value)
    {
        // A pick made before Power Paste started is not one: the sequence it started goes first
        _isPickPendingDuringPowerPaste = _powerPasteStatus.IsActive && value != null && value.Id != _clipNotToCopyOnSelection;

        _logger.LogInformation("[ClipListViewModel] SelectedClip changed to: {ClipId}, DatabaseKey: {DatabaseKey}",
            value?.Id, CurrentDatabaseKey);

        // Debounce clip selection to only process the final clip after navigation stops
        // This prevents UI flickering and wasted operations during rapid arrow key navigation
        _debouncedClipSelection.Invoke();
    }

    /// <summary>
    /// Processes the debounced clip selection.
    /// Called only after selection has stabilized (400ms with no further changes).
    /// Executed on a background thread by the debouncer, so marshals back to UI thread.
    /// </summary>
    private void ProcessClipSelection()
    {
        // Debouncer executes on background thread, so marshal to UI thread
        Application.Current.Dispatcher.InvokeAsync(() =>
        {
            _isPickPendingDuringPowerPaste = false;

            // The preview and the clipboard follow the list in use
            if (!IsInUse)
            {
                _logger.LogDebug("Selection not announced: another clip list is in use");
                return;
            }

            var clip = SelectedClip;
            if (clip == null)
                return;

            // Cancel previous clipboard operation if still running
            _setClipboardCts?.Cancel();
            _setClipboardCts?.Dispose();
            _setClipboardCts = null;

            // Send messenger event when selection changes
            var isUserSelection = clip.Id != _clipNotToCopyOnSelection;
            _messenger.Send(new ClipSelectedEvent(clip, CurrentDatabaseKey, isUserSelection));

            // Skip the clipboard for a clip selected without copying (just captured, or selected while loading)
            if (!isUserSelection)
                return;

            _clipNotToCopyOnSelection = null;

            // Power Paste holds the clipboard; picking a clip of its sequence moved the sequence there instead
            if (_powerPasteStatus.IsActive)
                return;

            // Automatically load the selected clip onto the system clipboard
            // This is ClipMate's standard "Pick, Flip, and Paste" behavior
            _setClipboardCts = new CancellationTokenSource();
            _ = SetClipboardContentAsync(clip, _setClipboardCts.Token);
        }, DispatcherPriority.DataBind); // After the grid's sync of this click (see GridControlSelectionSync), even on a stalled UI thread
    }

    /// <summary>
    /// Loads the clip's full content from the database and sets it to the Windows clipboard.
    /// Called automatically when a clip is selected (Pick, Flip, and Paste), or manually via double-click/Enter/context menu.
    /// </summary>
    public async Task SetClipboardContentAsync(Clip clip, CancellationToken cancellationToken = default)
    {
        try
        {
            // Get database context for the current database
            if (string.IsNullOrEmpty(CurrentDatabaseKey))
                throw new InvalidOperationException("No database is currently selected");

            await _currentClipWriter.MakeCurrentAsync(CurrentDatabaseKey, clip.Id,
                cancellationToken: cancellationToken);

            _logger.LogInformation("[ClipListViewModel] Set clipboard content for clip: {ClipId}", clip.Id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ClipListViewModel] Failed to set clipboard content for clip: {ClipId}", clip.Id);
        }
    }

    /// <summary>
    /// Loads a clip's full blob content (TextContent, ImageData, etc.) from the database into its
    /// transient properties, without touching the clipboard. Clips from the grid only carry
    /// metadata until hydrated - callers that inspect content (e.g. PowerPaste) must call this first.
    /// </summary>
    public async Task LoadBlobDataAsync(Clip clip, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(CurrentDatabaseKey))
            throw new InvalidOperationException("No database is currently selected");

        await _clipService.LoadBlobDataAsync(CurrentDatabaseKey, clip, cancellationToken);
    }

    /// <summary>
    /// Gets the currently selected clips ordered to match their position in the displayed grid
    /// (top to bottom), rather than whatever order the grid's selection API happens to report
    /// them in (e.g. click/selection order). Used by PowerPaste, where "Up"/"Down" direction only
    /// makes sense relative to the on-screen list order.
    /// </summary>
    public IReadOnlyList<Clip> GetSelectedClipsInDisplayOrder()
    {
        var displayIndexById = new Dictionary<Guid, int>();
        var clips = GetClipsAsShown();
        for (var i = 0; i < clips.Count; i++)
            displayIndexById[clips[i].Id] = i;

        return SelectedClips
            .OrderBy(p => displayIndexById.TryGetValue(p.Id, out var index)
                ? index
                : int.MaxValue)
            .ToList();
    }

    /// <summary>
    /// The clips Power Paste works through, in on-screen order: an extended selection, or with one clip selected, every
    /// clip from it to the end of the list in the direction of travel (ClipMate 7's manual: "from the selected clip to
    /// the end of the collection").
    /// </summary>
    public IReadOnlyList<Clip> GetClipsForPowerPaste(PowerPasteDirection direction)
    {
        var selected = GetSelectedClipsInDisplayOrder();
        if (selected.Count > 1)
            return selected;

        var start = selected.Count == 1
            ? selected[0]
            : SelectedClip;

        if (start == null)
            return [];

        var clips = GetClipsAsShown().ToList();
        var index = clips.FindIndex(p => p.Id == start.Id);
        if (index < 0)
            return [start];

        return direction == PowerPasteDirection.Down
            ? clips.Skip(index).ToList()
            : clips.Take(index + 1).ToList();
    }

    /// <summary>
    /// Determines if a clip should be displayed in the current view based on active filters.
    /// </summary>
    private bool ShouldDisplayClip(Clip clip, Guid? clipCollectionId, Guid? clipFolderId)
    {
        // Views that don't accept new clips (search results, trash, etc.) should reject them
        if (!AcceptsNewClips)
            return false;

        // If viewing a specific folder, only show clips in that folder
        if (CurrentFolderId.HasValue && CurrentCollectionId.HasValue)
            return clipFolderId == CurrentFolderId && clipCollectionId == CurrentCollectionId;

        // If viewing a specific collection, only show clips in that collection
        if (CurrentCollectionId.HasValue)
            return clipCollectionId == CurrentCollectionId;

        // Default view - show all clips (or implement your default logic)
        return true;
    }

    /// <summary>
    /// Loads specific clips by their IDs (used for search results). Must be called on the UI thread.
    /// </summary>
    /// <param name="clipIds">The list of clip IDs to load.</param>
    /// <param name="databaseKey">The database key to load clips from.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task LoadClipsByIdsAsync(IReadOnlyList<Guid> clipIds, string databaseKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clipIds);
        SupersedeViewSelection();
        ShowStoredSort(null);
        return ShowClipsByIdsAsync(clipIds, databaseKey, cancellationToken);
    }

    /// <summary>
    /// Shows the clips with <paramref name="clipIds" /> as search results, in that order, leaving out any that no longer
    /// exist. Selecting another view stops it.
    /// </summary>
    private async Task ShowClipsByIdsAsync(IReadOnlyList<Guid> clipIds, string databaseKey, CancellationToken cancellationToken)
    {
        CancelLoad();
        var database = BeginView(databaseKey, null, null);
        ShowsSearchResults = true;
        _shownSearchClipIds = clipIds;

        // Search results don't accept new clips
        AcceptsNewClips = false;

        using var load = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _loadCts = load;
        var token = load.Token;
        try
        {
            IsLoading = true;
            _logger.LogInformation("Loading {Count} clips by IDs for database: {DatabaseKey}", clipIds.Count, databaseKey);

            foreach (var item in clipIds)
            {
                var clip = await _clipService.GetByIdAsync(databaseKey, item, token);
                token.ThrowIfCancellationRequested();
                if (clip == null)
                    continue;

                _clipService.ShowLockState([clip]);
                Clips.Add(clip);
            }

            _logger.LogInformation("Retrieved {Count} clips from database '{DatabaseKey}'", Clips.Count, databaseKey);

            // Auto-select the first (most recent) clip without triggering clipboard operation
            SetSelectedClipWithoutClipboardOperation(Clips.FirstOrDefault());
            await NameCollectionsAsync(database, Clips.ToList(), token);
        }
        catch (OperationCanceledException)
        {
            // Another view was selected, or the view went away
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading clips by IDs for database: {DatabaseKey}", databaseKey);
            Clips.Clear();
        }
        finally
        {
            if (ReferenceEquals(_loadCts, load))
            {
                IsLoading = false;
                _loadCts = null;
            }
        }
    }

    /// <summary>
    /// Fills in the Collection column of search results already shown, from <paramref name="database" />'s tree, read
    /// once. A tree that cannot be read (the Peer went offline since the search, a damaged file) leaves the column
    /// empty and the results as they are; a tree that arrives after another view was shown is dropped.
    /// </summary>
    private async Task NameCollectionsAsync(IDatabase? database, IReadOnlyList<Clip> clips, CancellationToken cancellationToken)
    {
        if (database == null || clips.Count == 0)
            return;

        CollectionNames names;
        try
        {
            names = new CollectionNames(await database.GetTreeAsync(cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug("Collection names of Database {DatabaseKey} dropped: another view was shown before its tree arrived", database.Key);
            return;
        }
        catch (DatabaseUnavailableException ex)
        {
            _logger.LogInformation("Could not read the tree of Database {DatabaseKey} to name the search results' collections: {Reason}", database.Key, ex.Message);
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not read the tree of Database {DatabaseKey} to name the search results' collections", database.Key);
            return;
        }

        foreach (var item in clips)
            item.CollectionDisplay = names.Describe(item);
    }

    /// <summary>
    /// The collection and folder names of one Database's tree, looked up by the IDs a clip carries. IDs repeat across
    /// Databases, so one is only ever used for the clips of its own Database.
    /// </summary>
    private sealed class CollectionNames(IReadOnlyList<CollectionEntry> tree)
    {
        private readonly Dictionary<Guid, CollectionEntry> _entries = tree.ToDictionary(p => p.Id);

        /// <summary>
        /// Names the clip's collection, then each folder down to its own ("Inbox › Projects"); empty if the tree has
        /// no entry for it.
        /// </summary>
        public string Describe(Clip clip)
        {
            if ((clip.FolderId ?? clip.CollectionId) is not { } id)
                return string.Empty;

            var names = new List<string>();
            var seen = new HashSet<Guid>();
            for (Guid? current = id; current is { } entryId && seen.Add(entryId) && _entries.TryGetValue(entryId, out var entry); current = entry.ParentId)
                names.Add(entry.Title);

            names.Reverse();
            return TreePath.Join(names);
        }
    }

    /// <summary>
    /// Refreshes the clip list by loading what it shows again: a collection, folder or Trash is read again, local search
    /// results are read again by ID (leaving out clips deleted since), and Remote search results are shown again as the
    /// Peer returned them. With no view shown (no node selected yet), the list shows nothing.
    /// </summary>
    public async Task RefreshAsync()
    {
        if (CurrentDatabaseKey != null && _currentScope != null)
        {
            await LoadAsync(CurrentDatabaseKey, _currentScope, null, CancellationToken.None);
            return;
        }

        if (CurrentDatabaseKey != null && _shownSearchClipIds != null)
        {
            await ShowClipsByIdsAsync(_shownSearchClipIds, CurrentDatabaseKey, CancellationToken.None);
            return;
        }

        if (_shownRemoteSearch != null)
        {
            await ShowRemoteSearchResultsAsync(_shownRemoteSearch);
            return;
        }

        SelectedClip = null;
        SelectedClips.Clear();
        Clips.Clear();
    }

    /// <summary>
    /// Refreshes the list like <see cref="RefreshAsync" />, but selects the same clips again.
    /// </summary>
    public async Task RefreshKeepingSelectionAsync()
    {
        var selectedClipId = SelectedClip?.Id;
        var selectedClipIds = SelectedClips.Select(p => p.Id).ToHashSet();
        if (CurrentDatabaseKey != null && _currentScope != null)
            await LoadAsync(CurrentDatabaseKey, _currentScope, selectedClipId, CancellationToken.None);
        else
        {
            await RefreshAsync();
            if (selectedClipId is { } clipId)
                SelectClipWithoutCopying(clipId);
        }

        // Unless the user picked something else while it loaded
        if (selectedClipIds.Count < 2 || SelectedClip?.Id != selectedClipId || SelectedClips.Count > 1)
            return;

        foreach (var item in Clips.Where(p => selectedClipIds.Contains(p.Id) && !SelectedClips.Contains(p)).ToList())
            SelectedClips.Add(item);
    }

    /// <summary>
    /// Whether the list shows the Trash.
    /// </summary>
    public bool ShowsTrash => _currentScope is ClipListScope.Trash;

    /// <summary>
    /// Whether every one of these clips is in the list.
    /// </summary>
    public bool ShowsAll(string databaseKey, IReadOnlyList<Guid> clipIds)
    {
        if (!string.Equals(databaseKey, CurrentDatabaseKey, StringComparison.OrdinalIgnoreCase))
            return false;

        var shown = Clips.Select(p => p.Id).ToHashSet();
        return clipIds.All(shown.Contains);
    }

    /// <summary>
    /// Shows no clips, and why.
    /// </summary>
    protected void ShowUnavailable(string reason)
    {
        Clear();
        RemoteStatusMessage = reason;
    }

    /// <summary>
    /// Shows nothing, as before a collection was first shown.
    /// </summary>
    protected void Clear()
    {
        SupersedeViewSelection();
        CancelLoad();
        ShowStoredSort(null);
        RemoteStatusMessage = null;
        CurrentDatabaseKey = null;
        CurrentCollectionId = null;
        CurrentFolderId = null;
        _currentScope = null;
        AcceptsNewClips = false;
        IsReadOnly = false;
        IsRemoteDatabase = false;
        SelectedClip = null;
        SelectedClips.Clear();
        Clips.Clear();
    }

    /// <summary>
    /// Switches the view to list mode.
    /// </summary>
    public void SwitchToListView()
    {
        IsListView = true;
        IsGridView = false;
    }

    /// <summary>
    /// Switches the view to grid mode.
    /// </summary>
    public void SwitchToGridView()
    {
        IsGridView = true;
        IsListView = false;
    }

    partial void OnIsListViewChanged(bool value)
    {
        if (value)
            IsGridView = false;
    }

    partial void OnIsGridViewChanged(bool value)
    {
        if (value)
            IsListView = false;
    }
}
