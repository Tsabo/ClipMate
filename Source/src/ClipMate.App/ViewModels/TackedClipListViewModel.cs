using ClipMate.App.Models.TreeNodes;
using ClipMate.App.Services;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Services;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.ViewModels;

/// <summary>
/// Classic's second clip list. It stays tacked to one collection, whichever is active, and never changes the active
/// collection or where captures go. The collection is remembered.
/// </summary>
public sealed partial class TackedClipListViewModel : ClipListViewModel, IRecipient<CollectionTreeLoadedEvent>
{
    private readonly IConfigurationService _configurationService;
    private readonly ILogger<ClipListViewModel> _logger;
    private readonly IMessenger _messenger;
    private readonly CollectionTreeViewModel _tree;
    private (string DatabaseKey, ClipListScope Scope)? _shown;

    /// <summary>
    /// Whether the list is shown. While it isn't, it holds no clips.
    /// </summary>
    [ObservableProperty]
    private bool _isOpen;

    /// <summary>
    /// The name of the collection shown.
    /// </summary>
    [ObservableProperty]
    private string _title = string.Empty;

    /// <summary>
    /// Creates the list, closed.
    /// </summary>
    public TackedClipListViewModel(ICollectionService collectionService,
        IFolderService folderService,
        IClipService clipService,
        ICurrentClipWriter currentClipWriter,
        IQuickPasteService quickPasteService,
        PowerPasteStatus powerPasteStatus,
        IDatabases databases,
        IRemoteDatabaseService remoteDatabaseService,
        IMessenger messenger,
        CollectionTreeViewModel tree,
        IConfigurationService configurationService,
        ILogger<ClipListViewModel> logger)
        : base(collectionService, folderService, clipService, currentClipWriter, quickPasteService, powerPasteStatus, databases, remoteDatabaseService, messenger,
            logger, false)
    {
        _tree = tree ?? throw new ArgumentNullException(nameof(tree));
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _messenger = messenger;
        _logger = logger;
        _messenger.Register<CollectionTreeLoadedEvent>(this);
    }

    /// <summary>
    /// Gets the shown collection's node in the collection tree, or null when there is none.
    /// </summary>
    public TreeNodeBase? Node { get; private set; }

    /// <summary>
    /// Opens the list on the collection it was last tacked to, or on the default Database's first one.
    /// </summary>
    public Task OpenAsync()
    {
        IsOpen = true;
        return ShowTackedCollectionAsync();
    }

    /// <summary>
    /// Closes the list and lets go of its clips.
    /// </summary>
    public void Close()
    {
        IsOpen = false;
        Node = null;
        _shown = null;
        Clear();
    }

    /// <summary>
    /// Tacks the list to another collection and remembers it.
    /// </summary>
    public async Task TackAsync(TreeNodeBase node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (GetDatabase(node) is not { } database || GetScope(node) is not { } scope)
            return;

        var preferences = _configurationService.Configuration.Preferences;
        var collectionId = node is FolderTreeNode
            ? null
            : GetId(node);

        if (collectionId != null && (preferences.ClassicSecondListDatabase != database.DatabasePath || preferences.ClassicSecondListCollection != collectionId.ToString()))
        {
            preferences.ClassicSecondListDatabase = database.DatabasePath;
            preferences.ClassicSecondListCollection = collectionId.Value.ToString();
            _ = _configurationService.SaveAsync();
        }

        await ShowAsync(node, database.DatabasePath, scope);
    }

    /// <summary>
    /// Follows the collection when it was renamed, moved or deleted, or its Database opened or closed.
    /// </summary>
    public async void Receive(CollectionTreeLoadedEvent message)
    {
        try
        {
            await ShowTackedCollectionAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to bring the second clip list up to date");
        }
    }

    private async Task ShowTackedCollectionAsync()
    {
        // Until the tree has loaded there is nothing to look the collection up in
        var databases = _tree.RootNodes.OfType<DatabaseTreeNode>().ToList();
        if (!IsOpen || databases.Count == 0)
            return;

        var preferences = _configurationService.Configuration.Preferences;
        var hasCollection = Guid.TryParse(preferences.ClassicSecondListCollection, out var collectionId);
        if (!hasCollection)
        {
            await TackToFirstCollectionAsync(databases);
            return;
        }

        // The Database may only be closed or on a drive that isn't connected, so the list waits for it
        var database = databases.FirstOrDefault(p => string.Equals(p.DatabasePath, preferences.ClassicSecondListDatabase, StringComparison.OrdinalIgnoreCase));
        if (database is null or { HasError: true } or { Children.Count: 0 })
        {
            Node = null;
            _shown = null;
            ShowUnavailable(database == null
                ? "The Database of this collection isn't open. Click the title to choose another collection."
                : $"The Database {database.Name} can't be read. Click the title to choose another collection.");

            if (Title.Length == 0)
                Title = "Choose a Collection";

            return;
        }

        if (CollectionTreeNavigator.Flatten(database.Children).FirstOrDefault(p => GetId(p) == collectionId) is { } node && GetScope(node) is { } scope)
        {
            await ShowAsync(node, database.DatabasePath, scope);
            return;
        }

        var missing = Title;
        await TackToFirstCollectionAsync([database]);
        _logger.LogInformation("The second clip list's collection {CollectionId} no longer exists", collectionId);
        _messenger.Send(new StatusUpdateEvent(missing.Length > 0
            ? $"The collection {missing} no longer exists. The second ClipList now shows {Title}."
            : $"The second ClipList's collection no longer exists. It now shows {Title}."));
    }

    /// <summary>
    /// The active collection is already in the other list, so the first one that isn't active is more use, like the Safe
    /// that ClipMate 7 starts with.
    /// </summary>
    private async Task TackToFirstCollectionAsync(IReadOnlyList<DatabaseTreeNode> databases)
    {
        var defaultKey = _configurationService.Configuration.DefaultDatabase;
        var collections = databases.OrderByDescending(p => p.DatabasePath == defaultKey)
            .SelectMany(p => CollectionTreeNavigator.Flatten(p.Children))
            .OfType<CollectionTreeNode>()
            .ToList();

        var node = collections.Find(p => !ReferenceEquals(p, _tree.SelectedNode)) ?? collections.FirstOrDefault();

        if (node != null)
            await TackAsync(node);
    }

    private async Task ShowAsync(TreeNodeBase node, string databaseKey, ClipListScope scope)
    {
        Node = node;
        Title = node.Name;
        if (_shown == (databaseKey, scope))
            return;

        _shown = (databaseKey, scope);
        await LoadAsync(databaseKey, scope);

        // Tried again when the tree is next loaded
        if (RemoteStatusMessage != null)
            _shown = null;
    }

    private static DatabaseTreeNode? GetDatabase(TreeNodeBase node)
    {
        for (var current = node.Parent; current != null; current = current.Parent)
        {
            if (current is DatabaseTreeNode database)
                return database;
        }

        return null;
    }

    private static Guid? GetId(TreeNodeBase node) => node switch
    {
        FolderTreeNode folder => folder.Folder.Id,
        TrashcanVirtualCollectionNode trash => trash.VirtualId,
        var _ => CollectionTreeNavigator.GetCollection(node)?.Id,
    };

    // A collection moved into another one can become a folder of it
    private static ClipListScope? GetScope(TreeNodeBase node) => node switch
    {
        FolderTreeNode folder => new ClipListScope.Folder(folder.Folder.CollectionId, folder.Folder.Id),
        TrashcanVirtualCollectionNode => new ClipListScope.Trash(),
        var _ => CollectionTreeNavigator.GetCollection(node) is { } collection
            ? new ClipListScope.Collection(collection.Id)
            : null,
    };
}
