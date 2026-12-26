using ClipMate.App.Models.TreeNodes;
using ClipMate.App.ViewModels;
using ClipMate.App.Views.Dialogs;
using ClipMate.Core.Constants;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data.Services;
using CommunityToolkit.Mvvm.Messaging;
using DevExpress.Xpf.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.Services;

/// <summary>
/// Coordinates collection operations (add, delete, reload, resequence) across all windows.
/// Also handles navigation commands (switch to last/favorite collection).
/// </summary>
public class CollectionOperationsCoordinator :
    IRecipient<AddCollectionRequestedEvent>,
    IRecipient<DeleteCollectionRequestedEvent>,
    IRecipient<ReloadCollectionRequestedEvent>,
    IRecipient<ResequenceSortKeysRequestedEvent>,
    IRecipient<SwitchToLastCollectionRequestedEvent>,
    IRecipient<SwitchToFavoriteCollectionRequestedEvent>,
    IRecipient<RestoreClipsRequestedEvent>,
    IRecipient<SelectAllClipsRequestedEvent>,
    IRecipient<AppendClipsRequestedEvent>,
    IRecipient<ActivateDatabaseRequestedEvent>,
    IRecipient<DeactivateDatabaseRequestedEvent>,
    IRecipient<MoveToNamedCollectionRequestedEvent>,
    IRecipient<SelectNamedCollectionRequestedEvent>,
    IRecipient<SelectCollectionRequestedEvent>,
    IRecipient<SelectNextCollectionRequestedEvent>,
    IRecipient<ShowCollectionPropertiesRequestedEvent>
{
    private readonly IActiveWindowService _activeWindowService;
    private readonly IAppendMode _appendMode;
    private readonly IClipAppendService _clipAppendService;
    private readonly ClipLists _clipLists;
    private readonly IClipService _clipService;
    private readonly ICollectionService _collectionService;
    private readonly CollectionTreeViewModel _collectionTreeViewModel;
    private readonly IConfigurationService _configurationService;
    private readonly ICurrentClipWriter _currentClipWriter;
    private readonly IDatabaseManager _databaseManager;
    private readonly ILogger<CollectionOperationsCoordinator> _logger;
    private readonly IMessenger _messenger;
    private readonly IServiceProvider _serviceProvider;

    // Navigation state
    private TreeNodeBase? _lastSelectedNode;

    public CollectionOperationsCoordinator(IActiveWindowService activeWindowService,
        IAppendMode appendMode,
        ClipLists clipLists,
        CollectionTreeViewModel collectionTreeViewModel,
        IClipService clipService,
        IClipAppendService clipAppendService,
        ICollectionService collectionService,
        IConfigurationService configurationService,
        ICurrentClipWriter currentClipWriter,
        IDatabaseManager databaseManager,
        IMessenger messenger,
        IServiceProvider serviceProvider,
        ILogger<CollectionOperationsCoordinator> logger)
    {
        _activeWindowService = activeWindowService ?? throw new ArgumentNullException(nameof(activeWindowService));
        _appendMode = appendMode ?? throw new ArgumentNullException(nameof(appendMode));
        _clipLists = clipLists ?? throw new ArgumentNullException(nameof(clipLists));
        _collectionTreeViewModel = collectionTreeViewModel ?? throw new ArgumentNullException(nameof(collectionTreeViewModel));
        _clipService = clipService ?? throw new ArgumentNullException(nameof(clipService));
        _clipAppendService = clipAppendService ?? throw new ArgumentNullException(nameof(clipAppendService));
        _collectionService = collectionService ?? throw new ArgumentNullException(nameof(collectionService));
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _currentClipWriter = currentClipWriter ?? throw new ArgumentNullException(nameof(currentClipWriter));
        _databaseManager = databaseManager ?? throw new ArgumentNullException(nameof(databaseManager));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Register for all collection operation events
        _messenger.Register<AddCollectionRequestedEvent>(this);
        _messenger.Register<DeleteCollectionRequestedEvent>(this);
        _messenger.Register<ReloadCollectionRequestedEvent>(this);
        _messenger.Register<ResequenceSortKeysRequestedEvent>(this);
        _messenger.Register<SwitchToLastCollectionRequestedEvent>(this);
        _messenger.Register<SwitchToFavoriteCollectionRequestedEvent>(this);
        _messenger.Register<RestoreClipsRequestedEvent>(this);
        _messenger.Register<SelectAllClipsRequestedEvent>(this);
        _messenger.Register<AppendClipsRequestedEvent>(this);
        _messenger.Register<ActivateDatabaseRequestedEvent>(this);
        _messenger.Register<DeactivateDatabaseRequestedEvent>(this);
        _messenger.Register<MoveToNamedCollectionRequestedEvent>(this);
        _messenger.Register<SelectNamedCollectionRequestedEvent>(this);
        _messenger.Register<SelectCollectionRequestedEvent>(this);
        _messenger.Register<SelectNextCollectionRequestedEvent>(this);
        _messenger.Register<ShowCollectionPropertiesRequestedEvent>(this);

        // Track selection changes for "Switch to Last Collection" feature
        // Subscribe to the ViewModel's PropertyChanged to capture the previous selection before it changes
        _collectionTreeViewModel.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName == nameof(CollectionTreeViewModel.SelectedNode) && _collectionTreeViewModel.SelectedNode != null)
                _lastSelectedNode = _collectionTreeViewModel.SelectedNode;
        };

        _logger.LogDebug("CollectionOperationsCoordinator initialized and registered for events");
    }

    /// <summary>
    /// Handles ActivateDatabaseRequestedEvent to load a database.
    /// </summary>
    public async void Receive(ActivateDatabaseRequestedEvent message)
    {
        try
        {
            var loaded = await _databaseManager.LoadDatabaseAsync(message.DatabaseKey);
            if (loaded)
            {
                _logger.LogInformation("Activated database: {DatabaseKey}", message.DatabaseKey);
                SendStatus("Database activated");
                _messenger.Send(new RefreshCollectionTreeRequestedEvent());
            }
            else
                SendStatus("Failed to activate database", true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to activate database: {DatabaseKey}", message.DatabaseKey);
            SendStatus($"Failed to activate database: {ex.Message}", true);
        }
    }

    /// <summary>
    /// Handles AddCollectionRequestedEvent to create a new collection.
    /// </summary>
    public async void Receive(AddCollectionRequestedEvent message)
    {
        var databaseKey = GetDatabaseKeyForSelectedNode();
        if (string.IsNullOrEmpty(databaseKey))
        {
            SendStatus("No database selected");
            return;
        }

        if (RejectIfReadOnlyDatabase(databaseKey))
            return;

        // Get currently selected collection name for the dialog
        string? selectedCollectionName = null;
        Guid? parentId = null;

        if (_collectionTreeViewModel.SelectedNode is CollectionTreeNode selectedCollectionNode)
        {
            selectedCollectionName = selectedCollectionNode.Collection.Name;
            parentId = selectedCollectionNode.Collection.Id;
        }
        else if (_collectionTreeViewModel.SelectedNode is FolderTreeNode folderNode)
        {
            selectedCollectionName = folderNode.Folder.Name;
            parentId = folderNode.Folder.CollectionId;
        }

        // Show the Add Collection dialog
        var dialog = new AddCollectionDialog(selectedCollectionName)
        {
            Owner = _activeWindowService.DialogOwner,
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.CollectionName))
            return;

        try
        {
            // Determine parent based on user's positioning choice
            var effectiveParentId = dialog.PositionBelowSelected
                ? parentId
                : null;

            var collection = await _collectionService.CreateAsync(dialog.CollectionName, effectiveParentId, databaseKey);

            _logger.LogInformation("Created new collection: {Name} (ID: {Id})", collection.Name, collection.Id);
            SendStatus($"Created collection: {collection.Name}");

            // Refresh the collection tree
            _messenger.Send(new RefreshCollectionTreeRequestedEvent());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create collection");
            SendStatus($"Failed to create collection: {ex.Message}", true);
        }
    }

    /// <summary>
    /// Starts Auto-Append as ClipMate 7 does: an empty growing clip, titled "Append...", goes where a capture would, and each
    /// copy's text is added to it until Append is used again.
    /// </summary>
    private async Task StartAutoAppendAsync()
    {
        using var scope = _serviceProvider.CreateScope();
        if (await scope.ServiceProvider.GetRequiredService<ICaptureTargetResolver>().ResolveAsync() is not { } target)
        {
            SendStatus("Auto-Append needs an open Database", true);

            return;
        }

        var growingClip = await _clipService.CreateAsync(target.DatabaseKey, new Clip
        {
            Id = Guid.NewGuid(),
            Type = ClipType.Text,
            Title = "Append...",
            CustomTitle = true,
            CapturedAt = DateTimeOffset.Now,
            CollectionId = target.Collection.Id,
            FolderId = target.FolderId,
            Creator = Environment.UserName,
        });

        _messenger.Send(new ClipAddedEvent(growingClip, false, target.DatabaseKey, growingClip.CollectionId, growingClip.FolderId));
        _appendMode.Start(growingClip.Id, target.DatabaseKey);

        _logger.LogInformation("Auto-Append mode activated, growing clip {ClipId}", growingClip.Id);
        SendStatus("Auto-Append mode on — new copies will be combined until you click Append again");
    }

    /// <summary>
    /// Handles AppendClipsRequestedEvent to glue the text of the selected clips together into a new Current Clip, or to
    /// toggle Auto-Append mode when fewer than 2 clips are selected.
    /// </summary>
    public async void Receive(AppendClipsRequestedEvent message)
    {
        // DevExpress's BarCheckItem toggles its own checked visual on every click regardless of
        // the OneWay binding, so every path through this handler must push a refresh at the end
        // to resync the toolbar button back to the real IsAutoAppendActive state.
        try
        {
            if (_appendMode.IsActive)
            {
                _appendMode.Stop();
                _logger.LogInformation("Auto-Append mode deactivated");
                SendStatus("Auto-Append mode off");

                return;
            }

            var clipList = _clipLists.Current;
            var selectedClips = clipList.SelectedClips.ToList();

            if (selectedClips.Count < 2)
            {
                await StartAutoAppendAsync();

                return;
            }

            try
            {
                var databaseKey = clipList.CurrentDatabaseKey ?? _collectionService.GetActiveDatabaseKey();
                if (RejectIfReadOnlyDatabase(databaseKey))
                    return;

                // The new clip goes into the first clip's collection
                if (await _collectionService.AnyReadOnlyAsync(databaseKey!, [selectedClips[0].CollectionId]))
                {
                    _logger.LogDebug("Append refused: the clips' collection is read-only");
                    SendStatus(CollectionMessages.ReadOnly, true);

                    return;
                }

                // Append takes the plain text of any clip that has it; clips without any (an image, say) are left out
                foreach (var item in selectedClips.Where(p => string.IsNullOrEmpty(p.TextContent)))
                    await _clipService.LoadBlobDataAsync(databaseKey!, item);

                var textClips = selectedClips.Where(p => !string.IsNullOrEmpty(p.TextContent)).ToList();
                var skipped = selectedClips.Except(textClips).Select(p => p.DisplayTitle).ToList();
                var skippedNote = skipped.Count > 0
                    ? $" (left out, no text: {string.Join(", ", skipped)})"
                    : string.Empty;

                if (textClips.Count < 2)
                {
                    _logger.LogInformation("Nothing to append: {Count} of the selected clips have text", textClips.Count);
                    SendStatus($"Nothing to append: Append needs at least 2 clips with text{skippedNote}", true);

                    return;
                }

                var preferences = _configurationService.Configuration.Preferences;
                var separator = preferences.AppendSeparatorString;
                var stripTrailing = preferences.StripTrailingLineBreak;

                var resultClip = await _clipAppendService.AppendClipsAsync(textClips, separator, stripTrailing, databaseKey);

                _logger.LogInformation("Appended {Count} clips into new clip {ClipId}", textClips.Count, resultClip.Id);
                SendStatus($"Appended {textClips.Count} clips{skippedNote}");

                // Insert the newly created clip into the clip list
                _messenger.Send(new ClipAddedEvent(resultClip, false, databaseKey!, resultClip.CollectionId, resultClip.FolderId));
                clipList.SelectClipWithoutCopying(resultClip.Id);

                // The appended clip becomes the Current Clip, ready to paste (manual: Lesson 3, Append)
                await _currentClipWriter.MakeCurrentAsync(databaseKey!, resultClip.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to append clips");
                SendStatus($"Failed to append: {ex.Message}", true);
            }
        }
        finally
        {
            _messenger.Send(new StateRefreshRequestedEvent());
        }
    }

    /// <summary>
    /// Handles DeactivateDatabaseRequestedEvent to unload a database.
    /// </summary>
    public void Receive(DeactivateDatabaseRequestedEvent message)
    {
        try
        {
            var unloaded = _databaseManager.UnloadDatabase(message.DatabaseKey);
            if (unloaded)
            {
                _logger.LogInformation("Deactivated database: {DatabaseKey}", message.DatabaseKey);
                SendStatus("Database deactivated");
                _messenger.Send(new RefreshCollectionTreeRequestedEvent());
            }
            else
                SendStatus("Failed to deactivate database", true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to deactivate database: {DatabaseKey}", message.DatabaseKey);
            SendStatus($"Failed to deactivate database: {ex.Message}", true);
        }
    }

    /// <summary>
    /// Handles DeleteCollectionRequestedEvent to delete the selected collection or virtual collection.
    /// </summary>
    public async void Receive(DeleteCollectionRequestedEvent message)
    {
        Collection collection;
        string nodeType;

        if (_collectionTreeViewModel.SelectedNode is CollectionTreeNode collectionNode)
        {
            collection = collectionNode.Collection;
            nodeType = "collection";
        }
        else if (_collectionTreeViewModel.SelectedNode is VirtualCollectionTreeNode virtualNode)
        {
            collection = virtualNode.VirtualCollection;
            nodeType = "virtual collection";
        }
        else
        {
            SendStatus("No collection selected");
            return;
        }

        if (RejectIfReadOnlyDatabase(GetDatabaseKeyForSelectedNode()))
            return;

        // Don't allow deleting special collections
        if (collection.IsSpecial)
        {
            DXMessageBox.Show(
                _activeWindowService.DialogOwner,
                "Cannot delete special collections (Trash Can, etc.).",
                "Delete Collection",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            return;
        }

        // Confirm deletion
        var dialogMessage = nodeType == "virtual collection"
            ? $"Are you sure you want to delete the virtual collection '{collection.Name}'?\n\nThe saved query will be deleted, but the actual clips will remain in their original collections."
            : _collectionTreeViewModel.SelectedNode.Children.Count > 0
                ? $"Are you sure you want to delete the collection '{collection.Name}' and everything inside it?\n\nAll clips in this collection, and in the collections and folders inside it, will go to the Trashcan."
                : $"Are you sure you want to delete the collection '{collection.Name}'?\n\nAll clips in this collection will go to the Trashcan.";

        var result = DXMessageBox.Show(
            _activeWindowService.DialogOwner,
            dialogMessage,
            "Delete Collection",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
            return;

        try
        {
            await _collectionService.DeleteAsync(collection.Id);

            _logger.LogInformation("Deleted {NodeType}: {Name} (ID: {Id})", nodeType, collection.Name, collection.Id);
            SendStatus($"Deleted {nodeType}: {collection.Name}");

            // Refresh the collection tree
            _messenger.Send(new RefreshCollectionTreeRequestedEvent());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete collection: {CollectionId}", collection.Id);
            SendStatus($"Failed to delete collection: {ex.Message}", true);
        }
    }

    /// <summary>
    /// Handles MoveToNamedCollectionRequestedEvent to move selected clips to a named collection.
    /// </summary>
    public async void Receive(MoveToNamedCollectionRequestedEvent message)
    {
        var clipList = _clipLists.Current;
        var selectedClips = clipList.SelectedClips.ToList();

        if (selectedClips.Count == 0)
        {
            SendStatus("No clips selected");
            return;
        }

        var sourceDatabaseKey = clipList.CurrentDatabaseKey ?? GetDatabaseKeyForSelectedNode();
        if (string.IsNullOrEmpty(sourceDatabaseKey))
        {
            SendStatus("No database selected");
            return;
        }

        try
        {
            if (RejectIfReadOnlyDatabase(sourceDatabaseKey))
                return;

            // Find the target collection by name
            var targetCollection = await _collectionService.GetByNameAsync(message.CollectionName, sourceDatabaseKey);
            if (targetCollection == null)
            {
                SendStatus($"Collection '{message.CollectionName}' not found");
                return;
            }

            foreach (var item in selectedClips)
                await _clipService.MoveClipAsync(sourceDatabaseKey, item.Id, targetCollection.Id);

            _logger.LogInformation("Moved {Count} clips to collection {CollectionName}", selectedClips.Count, message.CollectionName);
            SendStatus($"Moved {selectedClips.Count} clip(s) to {message.CollectionName}");

            // Refresh the clip list
            _messenger.Send(new ReloadClipsRequestedEvent());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to move clips to {CollectionName}", message.CollectionName);
            SendStatus($"Failed to move clips: {ex.Message}", true);
        }
    }

    /// <summary>
    /// Handles ReloadCollectionRequestedEvent to refresh clips from the database.
    /// </summary>
    public void Receive(ReloadCollectionRequestedEvent message)
    {
        if (_collectionTreeViewModel.SelectedNode is CollectionTreeNode collectionNode)
        {
            var databaseKey = GetDatabaseKeyForSelectedNode();
            if (string.IsNullOrEmpty(databaseKey))
                return;

            // Trigger a reload of the current clip list
            _messenger.Send(new ReloadClipsRequestedEvent());
            SendStatus($"Reloaded collection: {collectionNode.Collection.Name}");
        }
        else
            SendStatus("No collection selected");
    }

    /// <summary>
    /// Handles ResequenceSortKeysRequestedEvent: asks for a start and a step, then renumbers the clips in the order shown.
    /// </summary>
    public async void Receive(ResequenceSortKeysRequestedEvent message)
    {
        var clipList = _clipLists.Current;
        var databaseKey = clipList.CurrentDatabaseKey ?? GetDatabaseKeyForSelectedNode();
        if (string.IsNullOrEmpty(databaseKey))
        {
            SendStatus("No database selected");
            return;
        }

        if (RejectIfReadOnlyDatabase(databaseKey))
            return;

        // A Remote Database, which is never in the configuration
        if (clipList.IsReadOnly)
        {
            SendStatus(DatabaseMessages.ReadOnly, true);
            return;
        }

        if (clipList.IsLoading)
        {
            SendStatus("The clips are still loading. Try again when they are all shown.");
            return;
        }

        try
        {
            var clips = GetClipsToResequence();
            if (clips.Count == 0)
            {
                SendStatus("No clips to resequence");
                return;
            }

            var preferences = _configurationService.Configuration.Preferences;
            var isSelection = clipList.SelectedClips.Count > 1;
            var dialog = new ResequenceSortKeysDialog(clips, isSelection, preferences.ResequenceStart, preferences.ResequenceStep)
            {
                Owner = _activeWindowService.DialogOwner,
            };

            if (dialog.ShowDialog() != true)
                return;

            preferences.ResequenceStart = dialog.Start;
            preferences.ResequenceStep = dialog.Step;
            await _configurationService.SaveAsync();

            await ResequenceAsync(databaseKey, clips, dialog.Start, dialog.Step);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to resequence sort keys");
            SendStatus($"Failed to resequence: {ex.Message}", true);
        }
    }

    /// <summary>
    /// The selected clips when there are several, as in ClipMate 7, otherwise every clip of the list; from top to bottom as shown.
    /// </summary>
    internal IReadOnlyList<Clip> GetClipsToResequence()
    {
        var clipList = _clipLists.Current;
        var query = new DisplayedClipsQuery();
        _messenger.Send(query);
        var displayed = query.Clips ?? clipList.Clips.ToList();
        if (clipList.SelectedClips.Count < 2)
            return displayed;

        var selectedIds = clipList.SelectedClips.Select(p => p.Id).ToHashSet();
        return displayed.Where(p => selectedIds.Contains(p.Id)).ToList();
    }

    internal async Task ResequenceAsync(string databaseKey, IReadOnlyList<Clip> clips, int start, int step)
    {
        var count = await _clipService.ResequenceSortKeysAsync(databaseKey, clips.Select(p => p.Id).ToList(), start, step);

        _logger.LogInformation("Resequenced the sort keys of {Count} clips in database {DatabaseKey} from {Start} by {Step}", count, databaseKey, start, step);
        SendStatus($"Resequenced {count} clip(s)");

        _messenger.Send(new ReloadClipsRequestedEvent());
    }

    /// <summary>
    /// Handles RestoreClipsRequestedEvent to restore clips from trash.
    /// </summary>
    public async void Receive(RestoreClipsRequestedEvent message)
    {
        var clipList = _clipLists.Current;
        var selectedClips = clipList.SelectedClips.ToList();

        if (selectedClips.Count == 0)
        {
            SendStatus("No clips selected");
            return;
        }

        var sourceDatabaseKey = clipList.CurrentDatabaseKey ?? GetDatabaseKeyForSelectedNode();
        if (string.IsNullOrEmpty(sourceDatabaseKey))
        {
            SendStatus("No database selected");
            return;
        }

        if (RejectIfReadOnlyDatabase(sourceDatabaseKey))
            return;

        try
        {
            // Show collection picker dialog
            var dialog = new CollectionPickerDialog(_serviceProvider)
            {
                Title = "Restore to Collection",
                WritableOnly = true,
                Message = $"Select a collection to restore {selectedClips.Count} clip(s) to:",
                Owner = _activeWindowService.DialogOwner,
            };

            await dialog.LoadCollectionsAsync();

            if (dialog.ShowDialog() != true || dialog.SelectedCollection == null)
                return;

            var targetCollectionId = dialog.SelectedCollection.Collection.Id;
            var targetDatabaseKey = dialog.SelectedDatabaseKey ?? sourceDatabaseKey;

            if (string.Equals(sourceDatabaseKey, targetDatabaseKey, StringComparison.OrdinalIgnoreCase))
                await _clipService.RestoreClipsAsync(sourceDatabaseKey, selectedClips.Select(p => p.Id).ToList(), targetCollectionId);
            else
            {
                // A clip in the Trash can't be read for a move, so it is first restored in place, then moved
                foreach (var item in selectedClips)
                {
                    await _clipService.RestoreClipsAsync(sourceDatabaseKey, [item.Id], item.CollectionId ?? targetCollectionId);
                    await _clipService.MoveClipCrossDatabaseAsync(sourceDatabaseKey, item.Id, targetDatabaseKey, targetCollectionId);
                }
            }

            _logger.LogInformation("Restored {Count} clips to collection {CollectionId}", selectedClips.Count, targetCollectionId);
            SendStatus($"Restored {selectedClips.Count} clip(s)");

            // The restored clips leave the Trash view
            _messenger.Send(new ClipsDeletedEvent(selectedClips.Select(p => p.Id).ToList(), sourceDatabaseKey));

            // The other list may show the collection they went to
            await _clipLists.RefreshOthersAsync(clipList);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to restore clips");
            SendStatus($"Failed to restore: {ex.Message}", true);
        }
    }

    /// <summary>
    /// Handles SelectAllClipsRequestedEvent to select all clips in the current list.
    /// </summary>
    public void Receive(SelectAllClipsRequestedEvent message)
    {
        var clipList = _clipLists.Current;
        clipList.SelectedClips.Clear();
        foreach (var item in clipList.Clips)
            clipList.SelectedClips.Add(item);

        SendStatus($"Selected {clipList.Clips.Count} clip(s)");
    }

    /// <summary>
    /// Handles SelectCollectionRequestedEvent: asks for a collection and shows it, as ClipMate 7's Select Collection does.
    /// </summary>
    public async void Receive(SelectCollectionRequestedEvent message)
    {
        var clipList = _clipLists.Current;
        try
        {
            var dialog = new CollectionPickerDialog(_serviceProvider)
            {
                Message = "Select a collection to show:",
                Owner = _activeWindowService.DialogOwner,
            };

            await dialog.LoadCollectionsAsync();

            if (dialog.ShowDialog() != true || dialog.SelectedCollectionId is not { } collectionId)
                return;

            if (FindCollectionNode(_collectionTreeViewModel.RootNodes, collectionId) is not { } node)
                SendStatus("Collection not found in tree");
            else if (message.ForListInUse && clipList is TackedClipListViewModel tacked)
                await tacked.TackAsync(node);
            else
                _collectionTreeViewModel.SelectedNode = node;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to select a collection");
        }
    }

    /// <summary>
    /// Handles SelectNextCollectionRequestedEvent: shows the next collection in the tree, then starts again at the top.
    /// </summary>
    public void Receive(SelectNextCollectionRequestedEvent message)
    {
        if (CollectionTreeNavigator.Next(_collectionTreeViewModel.RootNodes, _collectionTreeViewModel.SelectedNode) is { } node)
            _collectionTreeViewModel.SelectedNode = node;
        else
            _logger.LogDebug("Next collection skipped: the tree has no collections");
    }

    /// <summary>
    /// Handles SelectNamedCollectionRequestedEvent to select a named collection in the tree.
    /// </summary>
    public async void Receive(SelectNamedCollectionRequestedEvent message)
    {
        var databaseKey = GetDatabaseKeyForSelectedNode();
        if (string.IsNullOrEmpty(databaseKey))
        {
            // Use first loaded database if none selected
            var databaseManager = _serviceProvider.GetRequiredService<IDatabaseManager>();
            var firstDb = databaseManager.GetLoadedDatabases().FirstOrDefault();
            if (firstDb == null)
            {
                SendStatus("No database loaded");
                return;
            }

            databaseKey = firstDb.FilePath;
        }

        try
        {
            // Find the target collection by name
            var targetCollection = await _collectionService.GetByNameAsync(message.CollectionName, databaseKey);
            if (targetCollection == null)
            {
                SendStatus($"Collection '{message.CollectionName}' not found");
                return;
            }

            // Find and select the node in the tree
            var node = FindCollectionNode(_collectionTreeViewModel.RootNodes, targetCollection.Id);
            if (node != null)
            {
                _collectionTreeViewModel.SelectedNode = node;
                _logger.LogDebug("Selected collection: {CollectionName}", message.CollectionName);
            }
            else
                SendStatus($"Collection '{message.CollectionName}' not found in tree");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to select collection {CollectionName}", message.CollectionName);
            SendStatus($"Failed to select collection: {ex.Message}", true);
        }
    }

    /// <summary>
    /// Handles the main menu's Properties item by showing the same dialog as the tree's context menu.
    /// </summary>
    public async void Receive(ShowCollectionPropertiesRequestedEvent message)
    {
        var tree = _collectionTreeViewModel;
        if (!tree.CanShowProperties())
        {
            SendStatus("Select a database or collection to see its properties");
            return;
        }

        try
        {
            await tree.ShowPropertiesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to show properties");
            SendStatus($"Failed to show properties: {ex.Message}", true);
        }
    }

    /// <summary>
    /// Handles SwitchToFavoriteCollectionRequestedEvent (F6): shows the next favorite after the current collection, then starts
    /// again at the top.
    /// </summary>
    public void Receive(SwitchToFavoriteCollectionRequestedEvent message)
    {
        if (CollectionTreeNavigator.Next(_collectionTreeViewModel.RootNodes, _collectionTreeViewModel.SelectedNode, p => p.Favorite) is not { } node)
        {
            SendStatus("No favorite collection set");
            return;
        }

        _collectionTreeViewModel.SelectedNode = node;
        SendStatus($"Switched to favorite: {CollectionTreeNavigator.GetCollection(node)?.Name}");
    }

    /// <summary>
    /// Handles SwitchToLastCollectionRequestedEvent to navigate to the previously selected collection.
    /// </summary>
    public void Receive(SwitchToLastCollectionRequestedEvent message)
    {
        if (_lastSelectedNode == null)
        {
            SendStatus("No previous collection to switch to");
            return;
        }

        _collectionTreeViewModel.SelectedNode = _lastSelectedNode;
        _logger.LogDebug("Switched to last collection: {NodeName}", _lastSelectedNode.Name);
    }

    /// <summary>
    /// Tells the user that nothing in a read-only Database can be changed.
    /// </summary>
    /// <returns><c>true</c> if the Database is read-only, so the request was refused.</returns>
    private bool RejectIfReadOnlyDatabase(string? databaseKey)
    {
        if (string.IsNullOrEmpty(databaseKey) || !_configurationService.Configuration.IsDatabaseReadOnly(databaseKey))
            return false;

        _logger.LogDebug("Request refused: database {DatabaseKey} is read-only", databaseKey);
        SendStatus(DatabaseMessages.ReadOnly, true);
        return true;
    }

    /// <summary>
    /// Gets the database configuration key for the currently selected node.
    /// </summary>
    private string? GetDatabaseKeyForSelectedNode()
    {
        var node = _collectionTreeViewModel.SelectedNode;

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

    /// <summary>
    /// Recursively finds a collection node by ID in the tree.
    /// </summary>
    private static TreeNodeBase? FindCollectionNode(IEnumerable<TreeNodeBase> rootNodes, Guid collectionId)
    {
        foreach (var item in rootNodes)
        {
            if (item is DatabaseTreeNode dbNode)
            {
                var found = FindCollectionNodeRecursive(dbNode.Children, collectionId);
                if (found != null)
                    return found;
            }
            else
            {
                // Check if it's a collection node directly
                if (item is CollectionTreeNode collectionNode && collectionNode.Collection.Id == collectionId)
                    return item;

                var found = FindCollectionNodeRecursive(item.Children, collectionId);
                if (found != null)
                    return found;
            }
        }

        return null;
    }

    private static TreeNodeBase? FindCollectionNodeRecursive(IEnumerable<TreeNodeBase> nodes, Guid collectionId)
    {
        foreach (var item in nodes)
        {
            if (item is CollectionTreeNode collectionNode && collectionNode.Collection.Id == collectionId)
                return item;

            var found = FindCollectionNodeRecursive(item.Children, collectionId);
            if (found != null)
                return found;
        }

        return null;
    }

    /// <summary>
    /// Sends a status update message to be displayed in the UI.
    /// </summary>
    private void SendStatus(string message, bool isError = false) => _messenger.Send(new StatusUpdateEvent(message, isError));
}
