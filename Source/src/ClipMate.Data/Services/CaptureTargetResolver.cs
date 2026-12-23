using ClipMate.Core.Models;
using ClipMate.Core.Models.Capture;
using ClipMate.Core.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace ClipMate.Data.Services;

/// <inheritdoc cref="ICaptureTargetResolver" />
public sealed class CaptureTargetResolver : ICaptureTargetResolver
{
    private readonly ICollectionService _collectionService;
    private readonly IConfigurationService _configurationService;
    private readonly IDatabaseContextFactory _databaseContextFactory;
    private readonly IFolderService _folderService;
    private readonly ILogger<CaptureTargetResolver> _logger;

    public CaptureTargetResolver(ICollectionService collectionService,
        IFolderService folderService,
        IDatabaseContextFactory databaseContextFactory,
        IConfigurationService configurationService,
        ILogger<CaptureTargetResolver> logger)
    {
        _collectionService = collectionService ?? throw new ArgumentNullException(nameof(collectionService));
        _folderService = folderService ?? throw new ArgumentNullException(nameof(folderService));
        _databaseContextFactory = databaseContextFactory ?? throw new ArgumentNullException(nameof(databaseContextFactory));
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<CaptureTarget?> ResolveAsync(CancellationToken cancellationToken = default)
    {
        if (_collectionService.GetActiveDatabaseKey() is not { Length: > 0 } databaseKey)
            return null;

        if (_databaseContextFactory.IsReadOnly(databaseKey))
            return await ResolveInWritableDatabaseAsync(databaseKey, cancellationToken);

        var collection = await _collectionService.GetActiveAsync(cancellationToken);

        // The bounce, as in ClipMate 7: Read-only and virtual collections bounce like one that doesn't accept new clips
        if (!AcceptsCaptures(collection))
        {
            var bounced = await _collectionService.GetFirstAcceptingCollectionAsync(cancellationToken) ??
                          (await _collectionService.GetAllAsync(cancellationToken)).OrderBy(p => p.SortKey).First();

            _logger.LogInformation("Capture bounced from '{FromCollection}' to '{ToCollection}'", collection.Title, bounced.Title);
            collection = bounced;
        }

        return new CaptureTarget(databaseKey, collection, await GetFolderIdAsync(collection, cancellationToken));
    }

    /// <summary>
    /// Nothing can be saved in the active Database, so the capture goes to the first one that can be written to, as
    /// ordered in the Database options, open ones first. One that loads at startup counts even while it is closed, since
    /// going offline each day closes every Database until the next capture. In it, the capture goes to its first collection that accepts new clips, or just its first collection.
    /// </summary>
    private async Task<CaptureTarget?> ResolveInWritableDatabaseAsync(string readOnlyDatabaseKey, CancellationToken cancellationToken)
    {
        var openPaths = _databaseContextFactory.GetLoadedDatabasePaths()
            .Select(GetFullPath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var candidates = _configurationService.Configuration.Databases
            .Where(p => !_databaseContextFactory.IsReadOnly(p.Key))
            .Select(p => (p.Key, Database: p.Value, IsOpen: openPaths.Contains(GetFullPath(p.Value.FilePath))))
            .Where(p => p.IsOpen || p.Database.AutoLoad)
            .OrderByDescending(p => p.IsOpen);

        foreach (var (databaseKey, database, _) in candidates)
        {
            var collection = await _collectionService.GetFirstAcceptingCollectionAsync(databaseKey, cancellationToken) ??
                             (await _collectionService.GetAllByDatabaseKeyAsync(databaseKey, cancellationToken))
                             .Where(p => !p.IsVirtual)
                             .OrderBy(p => p.SortKey)
                             .FirstOrDefault();

            if (collection == null)
                continue;

            _logger.LogInformation("Capture saved to '{ToCollection}' in database '{ToDatabase}': the active database is read-only",
                collection.Title, database.Name);

            var rootFolders = await _databaseContextFactory.GetFolderRepository(databaseKey).GetRootFoldersAsync(collection.Id, cancellationToken);

            return new CaptureTarget(databaseKey, collection, FindInbox(rootFolders));
        }

        _logger.LogWarning("Capture has nowhere to go: the active database {DatabaseKey} is read-only and no other one can be written to",
            readOnlyDatabaseKey);

        return null;
    }

    private static string GetFullPath(string filePath) => Path.GetFullPath(Environment.ExpandEnvironmentVariables(filePath));

    private static Guid? FindInbox(IEnumerable<Folder> rootFolders) =>
        rootFolders.FirstOrDefault(p => p.FolderType == FolderType.Inbox)?.Id;

    private static bool AcceptsCaptures(Collection collection) =>
        collection is { AcceptNewClips: true, ReadOnly: false, IsVirtual: false };

    /// <summary>
    /// The active folder when it belongs to the target collection and takes captures, otherwise the collection's Inbox.
    /// </summary>
    private async Task<Guid?> GetFolderIdAsync(Collection collection, CancellationToken cancellationToken)
    {
        var activeFolder = await _folderService.GetActiveAsync(cancellationToken);
        if (activeFolder is { FolderType: not FolderType.SearchResults } && activeFolder.CollectionId == collection.Id)
            return activeFolder.Id;

        var rootFolders = await _folderService.GetRootFoldersAsync(collection.Id, cancellationToken);

        return FindInbox(rootFolders);
    }
}
