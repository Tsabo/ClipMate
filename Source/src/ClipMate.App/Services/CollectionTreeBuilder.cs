using ClipMate.App.Models.TreeNodes;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.Services;

/// <summary>
/// <see cref="ICollectionTreeBuilder" /> over <see cref="IDatabases" />. Every Database's collections and folders are
/// laid out by one rule from its flat <see cref="CollectionEntry" /> list. A local Database's nodes also carry its
/// <see cref="Collection" /> and <see cref="Folder" /> objects, which the tree's styles and its collection commands use.
/// </summary>
internal class CollectionTreeBuilder : ICollectionTreeBuilder
{
    private readonly ICollectionService _collectionService;
    private readonly IConfigurationService _configurationService;
    private readonly IDatabases _databases;
    private readonly ILogger<CollectionTreeBuilder> _logger;

    public CollectionTreeBuilder(IConfigurationService configurationService,
        IDatabases databases,
        ICollectionService collectionService,
        ILogger<CollectionTreeBuilder> logger)
    {
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _databases = databases ?? throw new ArgumentNullException(nameof(databases));
        _collectionService = collectionService ?? throw new ArgumentNullException(nameof(collectionService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<IEnumerable<TreeNodeBase>> BuildTreeAsync(TreeNodeType excludeNodes, CancellationToken cancellationToken = default)
    {
        var result = new List<TreeNodeBase>();
        foreach (var item in _databases.All.Where(p => p.Remote == null))
        {
            var databaseNode = new DatabaseTreeNode(item.Name, item.Key, !item.IsAvailable);
            if (item.IsAvailable)
            {
                try
                {
                    foreach (var child in await BuildChildrenAsync(item, databaseNode, excludeNodes, cancellationToken))
                        databaseNode.Children.Add(child);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Failed to load collections from database: {DatabaseName}", item.Name);
                }
            }

            // Expand the default database node by default
            if (item.Key == _configurationService.Configuration.DefaultDatabase)
                databaseNode.IsExpanded = true;

            result.Add(databaseNode);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TreeNodeBase>> BuildChildrenAsync(IDatabase database, TreeNodeBase databaseNode,
        TreeNodeType excludeNodes = TreeNodeType.None, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(databaseNode);

        var entries = await database.GetTreeAsync(cancellationToken);

        // A local Database's nodes carry the collections themselves, for the tree's styles and its collection commands
        var collections = database.Remote == null
            ? (await _collectionService.GetAllByDatabaseKeyAsync(database.Key, cancellationToken)).ToDictionary(p => p.Id)
            : [];

        var result = BuildChildren(databaseNode, entries, collections, _configurationService.Configuration.Preferences.SortCollectionsAlphabetically,
            !excludeNodes.HasFlag(TreeNodeType.VirtualCollection));

        // The Trashcan and Search Results of a local Database follow its collections
        if (database.Remote == null && !excludeNodes.HasFlag(TreeNodeType.SpecialCollection))
        {
            result.Add(new TrashcanVirtualCollectionNode(database.Key) { Parent = databaseNode });
            result.Add(new SearchResultsVirtualCollectionNode(database.Key) { Parent = databaseNode });
        }

        return result;
    }

    /// <summary>
    /// Lays out the flat list: collections with the collections and folders in them (see <see cref="CollectionEntry.ByParent" />),
    /// then a "Virtual" container with the Smart and SQL-based collections.
    /// </summary>
    private static List<TreeNodeBase> BuildChildren(TreeNodeBase databaseNode, IReadOnlyList<CollectionEntry> entries,
        Dictionary<Guid, Collection> collections, bool sortAlphabetically, bool includeVirtual)
    {
        var byParent = CollectionEntry.ByParent(entries);
        var smart = entries.Where(p => p.Kind is CollectionEntryKind.Smart or CollectionEntryKind.SqlBased).ToList();

        var result = new List<TreeNodeBase>();
        foreach (var item in Order(byParent[null], sortAlphabetically))
        {
            var node = CreateCollectionNode(item, collections, databaseNode);
            AddNested(node, item.Id, byParent, collections, sortAlphabetically);
            result.Add(node);
        }

        if (includeVirtual && smart.Count > 0)
        {
            var container = new VirtualCollectionsContainerNode { Parent = databaseNode, IsUnavailable = databaseNode.IsUnavailable };
            foreach (var item in Order(smart, sortAlphabetically))
                container.Children.Add(CreateCollectionNode(item, collections, container));

            result.Add(container);
        }

        return result;
    }

    private static void AddNested(TreeNodeBase parent, Guid parentId, ILookup<Guid?, CollectionEntry> byParent, Dictionary<Guid, Collection> collections,
        bool sortAlphabetically)
    {
        // Folders keep their own order, before the collections, when collections are sorted alphabetically
        var nested = sortAlphabetically
            ? byParent[parentId].Where(p => p.Kind == CollectionEntryKind.Folder).OrderBy(p => p.SortKey)
                .Concat(Order(byParent[parentId].Where(p => p.Kind != CollectionEntryKind.Folder), true))
            : Order(byParent[parentId], false);

        foreach (var item in nested)
        {
            var node = item.Kind == CollectionEntryKind.Folder
                ? CreateFolderNode(item, collections, parent)
                : CreateCollectionNode(item, collections, parent);

            AddNested(node, item.Id, byParent, collections, sortAlphabetically);
            parent.Children.Add(node);
        }
    }

    private static TreeNodeBase CreateFolderNode(CollectionEntry entry, Dictionary<Guid, Collection> collections, TreeNodeBase parent)
    {
        TreeNodeBase node = collections.TryGetValue(entry.Id, out var collection)
            ? new FolderTreeNode(Folder.FromCollection(collection))
            : new RemoteFolderTreeNode(entry);

        node.Parent = parent;
        node.IsUnavailable = parent.IsUnavailable;
        return node;
    }

    private static TreeNodeBase CreateCollectionNode(CollectionEntry entry, Dictionary<Guid, Collection> collections, TreeNodeBase parent)
    {
        TreeNodeBase node = collections.TryGetValue(entry.Id, out var collection)
            ? entry.Kind is CollectionEntryKind.Smart or CollectionEntryKind.SqlBased
                ? new VirtualCollectionTreeNode(collection)
                : new CollectionTreeNode(collection)
            : new RemoteCollectionTreeNode(entry);

        node.Parent = parent;
        node.IsUnavailable = parent.IsUnavailable;
        return node;
    }

    private static IEnumerable<CollectionEntry> Order(IEnumerable<CollectionEntry> entries, bool sortAlphabetically) =>
        sortAlphabetically
            ? entries.OrderBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase)
            : entries.OrderBy(p => p.SortKey);
}
