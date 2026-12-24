using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ClipMate.Data.Services;

/// <summary>
/// Service for managing collections.
/// Registered as singleton to maintain in-memory active collection state across the application.
/// </summary>
public class CollectionService : ICollectionService
{
    private readonly IConfigurationService _configurationService;
    private readonly IDatabaseContextFactory _contextFactory;
    private readonly IDatabaseManager _databaseManager;
    private Guid? _activeCollectionId;
    private string? _activeDatabaseKey;

    public CollectionService(IDatabaseManager databaseManager, IDatabaseContextFactory contextFactory, IConfigurationService configurationService)
    {
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _databaseManager = databaseManager ?? throw new ArgumentNullException(nameof(databaseManager));
        _contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
    }

    public async Task<Collection> CreateAsync(string name, string? description = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (_activeDatabaseKey == null)
            throw new InvalidOperationException("No active database set. Cannot create collection.");

        _contextFactory.ThrowIfReadOnly(_activeDatabaseKey);

        var collection = new Collection
        {
            Id = Guid.NewGuid(),
            Name = name,
            Description = description,
            SortColumn = ClipListSort.Default.ToStored(),
            CreatedAt = DateTime.UtcNow,
            ModifiedAt = DateTime.UtcNow,
            AcceptNewClips = _configurationService.Configuration.Preferences.DefaultAcceptClipsFromClipboard,
        };

        var repository = _contextFactory.GetCollectionRepository(_activeDatabaseKey);
        return await repository.CreateAsync(collection, cancellationToken);
    }

    public async Task<Collection?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (_activeDatabaseKey == null)
            throw new InvalidOperationException("No active database set.");

        var repository = _contextFactory.GetCollectionRepository(_activeDatabaseKey);
        return await repository.GetByIdAsync(id, cancellationToken);
    }

    public async Task<IReadOnlyList<Collection>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var allCollections = new List<Collection>();

        foreach (var (_, context) in _databaseManager.CreateAllDatabaseContexts())
        {
            await using (context)
            {
                var collections = await context.Collections.ToListAsync(cancellationToken);
                allCollections.AddRange(collections);
            }
        }

        return allCollections;
    }

    public async Task<IReadOnlyList<Collection>> GetAllByDatabaseKeyAsync(string databaseKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseKey);

        var repository = _contextFactory.GetCollectionRepository(databaseKey);
        return await repository.GetAllAsync(cancellationToken);
    }

    public async Task<Collection> GetActiveAsync(CancellationToken cancellationToken = default)
    {
        if (_activeCollectionId == null)
            throw new InvalidOperationException("No active collection set.");

        if (_activeDatabaseKey == null)
            throw new InvalidOperationException("Active collection database key is not set.");

        // Use contextFactory which handles both config keys and file paths
        var repository = _contextFactory.GetCollectionRepository(_activeDatabaseKey);
        var collection = await repository.GetByIdAsync(_activeCollectionId.Value, cancellationToken);

        return collection ?? throw new InvalidOperationException($"Active collection {_activeCollectionId} not found in database '{_activeDatabaseKey}'.");
    }

    public string? GetActiveDatabaseKey() => _activeDatabaseKey;

    public async Task<Collection?> GetFirstAcceptingCollectionAsync(CancellationToken cancellationToken = default) =>
        _activeDatabaseKey == null
            ? null
            : await GetFirstAcceptingCollectionAsync(_activeDatabaseKey, cancellationToken);

    public async Task<Collection?> GetFirstAcceptingCollectionAsync(string databaseKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseKey);

        // Use contextFactory which handles both config keys and file paths
        var repository = _contextFactory.GetCollectionRepository(databaseKey);
        var collections = await repository.GetAllAsync(cancellationToken);

        // Find first non-virtual collection that accepts new clips, ordered by SortKey
        return collections
            .Where(p =>
                !(p.LmType == CollectionLmType.Virtual || p.ListType == CollectionListType.Smart || p.ListType == CollectionListType.SqlBased) // not virtual
                && p is { AcceptNewClips: true, ReadOnly: false })
            .OrderBy(p => p.SortKey)
            .FirstOrDefault();
    }

    public async Task SetActiveAsync(Guid id, string databaseKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseKey);

        // Runs on a worker thread: Microsoft.Data.Sqlite completes synchronously, and this is called on the UI thread
        // when a collection is clicked. The active collection is set back on the caller's thread.
        var collection = await Task.Run(() => _contextFactory.GetCollectionRepository(databaseKey).GetByIdAsync(id, cancellationToken), cancellationToken);

        if (collection == null)
            throw new ArgumentException($"Collection {id} not found in database '{databaseKey}'.", nameof(id));

        _activeCollectionId = id;
        _activeDatabaseKey = databaseKey;
    }

    public async Task UpdateAsync(Collection collection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collection);

        if (_activeDatabaseKey == null)
            throw new InvalidOperationException("No active database set. Cannot update collection.");

        _contextFactory.ThrowIfReadOnly(_activeDatabaseKey);

        collection.ModifiedAt = DateTime.UtcNow;

        var repository = _contextFactory.GetCollectionRepository(_activeDatabaseKey);
        var updated = await repository.UpdateAsync(collection, cancellationToken);

        if (!updated)
            throw new InvalidOperationException($"Failed to update collection {collection.Id}.");
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (_activeDatabaseKey == null)
            throw new InvalidOperationException("No active database set. Cannot delete collection.");

        _contextFactory.ThrowIfReadOnly(_activeDatabaseKey);

        var databaseKey = _activeDatabaseKey; // Save before potentially clearing

        await using var dbContext = _databaseManager.CreateDatabaseContext(databaseKey)
                                    ?? throw new InvalidOperationException($"Database context for '{databaseKey}' not found");

        var collection = await dbContext.Collections.FindAsync([id], cancellationToken);
        if (collection == null)
            throw new InvalidOperationException($"Collection {id} not found.");

        // Everything the tree shows inside the collection goes with it
        var childCollections = await GetDescendantsAsync(dbContext, id, cancellationToken);
        var ids = childCollections.Select(p => p.Id).Append(id).ToList();

        if (childCollections.FirstOrDefault(p => p.ReadOnly) is { } readOnly)
            throw new InvalidOperationException(CollectionMessages.ReadOnlyInside(readOnly.Title));

        if (_activeCollectionId == id)
        {
            _activeCollectionId = null;
            _activeDatabaseKey = null;
        }

        // The clips can be restored from the Trashcan, as in ClipMate 7, to any collection: theirs is gone.
        // Even virtual collections might have orphaned clips due to bugs
        var clips = await dbContext.Clips
            .Where(p => p.CollectionId != null && ids.Contains(p.CollectionId.Value) || p.FolderId != null && ids.Contains(p.FolderId.Value))
            .ToListAsync(cancellationToken);

        foreach (var item in clips)
        {
            item.CollectionId = null;
            item.FolderId = null;
            if (item.Del)
                continue;

            item.Del = true;
            item.DelDate = DateTimeOffset.Now;
        }

        if (childCollections.Count > 0)
            dbContext.Collections.RemoveRange(childCollections);

        if (clips.Count > 0 || childCollections.Count > 0)
            await dbContext.SaveChangesAsync(cancellationToken);

        // Now delete the collection itself
        var repository = _contextFactory.GetCollectionRepository(databaseKey);
        var deleted = await repository.DeleteAsync(id, cancellationToken);

        if (!deleted)
            throw new InvalidOperationException($"Failed to delete collection {id}.");
    }

    /// <summary>
    /// The collections and folders inside <paramref name="id" />, at any depth.
    /// </summary>
    private static async Task<List<Collection>> GetDescendantsAsync(ClipMateDbContext dbContext, Guid id, CancellationToken cancellationToken)
    {
        var byParent = (await dbContext.Collections.Where(p => p.ParentId != null).ToListAsync(cancellationToken)).ToLookup(p => p.ParentId!.Value);
        var result = new List<Collection>();
        var seen = new HashSet<Guid> { id };
        var pending = new Queue<Guid>([id]);
        while (pending.TryDequeue(out var parentId))
        {
            foreach (var item in byParent[parentId].Where(p => seen.Add(p.Id)))
            {
                result.Add(item);
                pending.Enqueue(item.Id);
            }
        }

        return result;
    }

    public async Task<bool> AnyReadOnlyAsync(string databaseKey, IEnumerable<Guid?> collectionIds, CancellationToken cancellationToken = default)
    {
        var repository = _contextFactory.GetCollectionRepository(databaseKey);
        foreach (var item in collectionIds.OfType<Guid>().Distinct())
        {
            if (await repository.GetByIdAsync(item, cancellationToken) is { ReadOnly: true })
                return true;
        }

        return false;
    }

    public async Task<ClipListSort?> GetSortAsync(string databaseKey, Guid collectionId, CancellationToken cancellationToken = default)
    {
        await using var dbContext = _databaseManager.CreateDatabaseContext(databaseKey)
                                    ?? throw new InvalidOperationException($"Database context for '{databaseKey}' not found");

        var collection = await dbContext.Collections.AsNoTracking().FirstOrDefaultAsync(p => p.Id == collectionId, cancellationToken);

        return collection is null or { SortColumn: 0, IsVirtual: true }
            ? null
            : ClipListSort.FromStored(collection.SortColumn);
    }

    public async Task SetSortAsync(string databaseKey, Guid collectionId, ClipListSort sort, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sort);
        _contextFactory.ThrowIfReadOnly(databaseKey);

        await using var dbContext = _databaseManager.CreateDatabaseContext(databaseKey)
                                    ?? throw new InvalidOperationException($"Database context for '{databaseKey}' not found");

        var column = sort.ToStored();
        await dbContext.Collections
            .Where(p => p.Id == collectionId)
            .ExecuteUpdateAsync(p => p
                .SetProperty(q => q.SortColumn, column)
                .SetProperty(q => q.SortAscending, sort.Ascending), cancellationToken);
    }

    public async Task<int> GetCollectionItemCountAsync(Guid collectionId, string databaseKey, CancellationToken cancellationToken = default)
    {
        await using var dbContext = _databaseManager.CreateDatabaseContext(databaseKey)
                                    ?? throw new InvalidOperationException($"Database context for '{databaseKey}' not found");

        return await dbContext.Clips
            .CountAsync(p => p.CollectionId == collectionId && !p.Del, cancellationToken);
    }

    public async Task<bool> MoveCollectionUpAsync(Guid collectionId, string databaseKey, CancellationToken cancellationToken = default) =>
        await MoveCollectionAsync(collectionId, -1, databaseKey, cancellationToken);

    public async Task<bool> MoveCollectionDownAsync(Guid collectionId, string databaseKey, CancellationToken cancellationToken = default) =>
        await MoveCollectionAsync(collectionId, 1, databaseKey, cancellationToken);

    public async Task ReorderCollectionsAsync(List<Guid> droppedCollectionIds,
        Guid targetCollectionId,
        bool insertAfter,
        string databaseKey,
        CancellationToken cancellationToken = default)
    {
        _contextFactory.ThrowIfReadOnly(databaseKey);

        await using var dbContext = _databaseManager.CreateDatabaseContext(databaseKey)
                                    ?? throw new InvalidOperationException($"Database context for '{databaseKey}' not found");

        var (parentId, siblings) = await GetSiblingsAsync(dbContext, targetCollectionId, cancellationToken);

        // The dropped collections go where the target is, which can be inside another collection or folder, but never
        // inside themselves
        var collections = dbContext.Collections.Local.ToDictionary(p => p.Id);
        var ancestors = GetWithAncestors(parentId, collections);
        var isReadOnly = parentId is { } id && collections[id].ReadOnly;
        var droppedCollections = collections.Values
            .Where(p => droppedCollectionIds.Contains(p.Id) && p.Id != targetCollectionId && !p.IsVirtual && !ancestors.Contains(p.Id))
            .Where(p => !isReadOnly || p.ParentId == parentId)
            .OrderBy(p => p.SortKey)
            .ThenBy(p => p.Title, StringComparer.Ordinal)
            .ToList();

        foreach (var item in droppedCollections)
        {
            siblings.Remove(item);
            SetParent(item, parentId);
        }

        // Find target collection index
        var targetIndex = siblings.FindIndex(p => p.Id == targetCollectionId);
        if (targetIndex < 0)
            throw new InvalidOperationException($"Target collection {targetCollectionId} not found");

        // Insert dropped collections at new position
        var insertIndex = insertAfter
            ? targetIndex + 1
            : targetIndex;

        siblings.InsertRange(insertIndex, droppedCollections);
        Renumber(siblings);

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> NestCollectionsAsync(IReadOnlyCollection<Guid> collectionIds, Guid? parentId, string databaseKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionIds);
        _contextFactory.ThrowIfReadOnly(databaseKey);

        await using var dbContext = _databaseManager.CreateDatabaseContext(databaseKey)
                                    ?? throw new InvalidOperationException($"Database context for '{databaseKey}' not found");

        var collections = await dbContext.Collections.ToDictionaryAsync(p => p.Id, cancellationToken);
        if (parentId is { } id && (!collections.TryGetValue(id, out var parent) || parent.IsVirtual || parent.ReadOnly))
            return 0;

        var ancestors = GetWithAncestors(parentId, collections);
        var moved = collections.Values
            .Where(p => collectionIds.Contains(p.Id) && p.ParentId != parentId && !p.IsVirtual && !ancestors.Contains(p.Id))
            .OrderBy(p => p.SortKey)
            .ThenBy(p => p.Title, StringComparer.Ordinal)
            .ToList();

        var sortKey = collections.Values
            .Where(p => p.ParentId == parentId && !p.IsVirtual)
            .Select(p => p.SortKey)
            .DefaultIfEmpty()
            .Max();

        foreach (var item in moved)
        {
            SetParent(item, parentId);
            item.SortKey = sortKey += 100;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return moved.Count;
    }

    /// <summary>
    /// A collection and everything it is in, none of which can go inside it.
    /// </summary>
    private static HashSet<Guid> GetWithAncestors(Guid? collectionId, Dictionary<Guid, Collection> collections)
    {
        var ancestors = new HashSet<Guid>();
        for (var ancestorId = collectionId; ancestorId is { } ancestor && ancestors.Add(ancestor);)
            ancestorId = collections[ancestor].ParentId is { } next && collections.ContainsKey(next) ? next : null;

        return ancestors;
    }

    /// <summary>
    /// Puts <paramref name="collection" /> in <paramref name="parentId" />. One of the Folder type directly under its
    /// Database, such as Safe, is shown as a collection and holds clips as one; inside another, that type would make it a
    /// folder, which doesn't show those clips. So it becomes a normal collection.
    /// </summary>
    private static void SetParent(Collection collection, Guid? parentId)
    {
        if (collection is { ParentId: null, LmType: CollectionLmType.Folder } && parentId != null)
            collection.LmType = CollectionLmType.Normal;

        collection.ParentId = parentId;
        collection.ParentGuid = parentId ?? Guid.Empty;
    }

    /// <summary>
    /// Swaps a collection's place with the sibling <paramref name="offset" /> positions away, as the tree shows them.
    /// </summary>
    private async Task<bool> MoveCollectionAsync(Guid collectionId, int offset, string databaseKey, CancellationToken cancellationToken)
    {
        _contextFactory.ThrowIfReadOnly(databaseKey);

        await using var dbContext = _databaseManager.CreateDatabaseContext(databaseKey)
                                    ?? throw new InvalidOperationException($"Database context for '{databaseKey}' not found");

        var (_, siblings) = await GetSiblingsAsync(dbContext, collectionId, cancellationToken);
        var currentIndex = siblings.FindIndex(p => p.Id == collectionId);
        var otherIndex = currentIndex + offset;
        if (currentIndex < 0 || otherIndex < 0 || otherIndex >= siblings.Count) // At the end already, or not found
            return false;

        var currentCollection = siblings[currentIndex];
        var otherCollection = siblings[otherIndex];

        // Swapping equal keys would change nothing, so spread the keys out first
        if (currentCollection.SortKey == otherCollection.SortKey)
            Renumber(siblings);

        (otherCollection.SortKey, currentCollection.SortKey) = (currentCollection.SortKey, otherCollection.SortKey);

        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// The collections and folders the tree shows beside a collection, itself included, in the order it shows them, and what
    /// it shows them in (<c>null</c> for the Database). Empty when the collection isn't found or is virtual.
    /// </summary>
    private static async Task<(Guid? ParentId, List<Collection> Siblings)> GetSiblingsAsync(ClipMateDbContext dbContext, Guid collectionId,
        CancellationToken cancellationToken)
    {
        var collections = await dbContext.Collections.ToListAsync(cancellationToken);
        var group = CollectionEntry.ByParent(collections.Select(CollectionEntry.From).ToList())
            .FirstOrDefault(p => p.Any(x => x.Id == collectionId));

        if (group == null)
            return (null, []);

        var ids = group.Select(p => p.Id).ToHashSet();
        return (group.Key, collections.Where(p => ids.Contains(p.Id))
            .OrderBy(p => p.SortKey)
            .ThenBy(p => p.Title, StringComparer.Ordinal)
            .ToList());
    }

    /// <summary>
    /// Gives <paramref name="collections" /> sort keys 100, 200, 300... in their current order, as ClipMate 7 spaces them.
    /// </summary>
    private static void Renumber(List<Collection> collections)
    {
        for (var i = 0; i < collections.Count; i++)
            collections[i].SortKey = (i + 1) * 100;
    }

    public async Task<Collection> CreateAsync(string name, Guid? parentId, string databaseKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _contextFactory.ThrowIfReadOnly(databaseKey);

        await using var dbContext = _databaseManager.CreateDatabaseContext(databaseKey)
                                    ?? throw new InvalidOperationException($"Database context for '{databaseKey}' not found");

        // Get the max SortKey to place new collection at the end
        var maxSortKey = await dbContext.Collections
            .Where(Collection.NotVirtual)
            .Where(p => p.ParentId == parentId)
            .MaxAsync(p => (int?)p.SortKey, cancellationToken) ?? 0;

        var collection = new Collection
        {
            Id = Guid.NewGuid(),
            Name = name,
            ParentId = parentId,
            ParentGuid = parentId,
            SortKey = maxSortKey + 10,
            CreatedAt = DateTime.UtcNow,
            ModifiedAt = DateTime.UtcNow,
            AcceptNewClips = _configurationService.Configuration.Preferences.DefaultAcceptClipsFromClipboard,
            LmType = CollectionLmType.Normal,
            ListType = CollectionListType.Normal,
            SortColumn = ClipListSort.Default.ToStored(),
        };

        dbContext.Collections.Add(collection);
        await dbContext.SaveChangesAsync(cancellationToken);
        return collection;
    }

    public async Task<Collection?> GetByNameAsync(string name, string databaseKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        await using var dbContext = _databaseManager.CreateDatabaseContext(databaseKey)
                                    ?? throw new InvalidOperationException($"Database context for '{databaseKey}' not found");

        return await dbContext.Collections
            .Where(Collection.NotVirtual)
            .Where(p => p.Name == name)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
