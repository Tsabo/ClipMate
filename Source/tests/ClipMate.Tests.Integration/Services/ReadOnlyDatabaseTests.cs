using System.Security.Cryptography;
using ClipMate.Core.Constants;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Core.ValueObjects;
using ClipMate.Data;
using ClipMate.Data.Services;
using ClipMate.Platform;
using ClipMate.Platform.Services;
using ClipMate.Tests.Integration.Fakes;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClipMate.Tests.Integration.Services;

/// <summary>
/// A database with Read Only set, on real files: every change is refused with a clear message and the file stays exactly
/// as it was, while it can still be read. New clips go to the first database that can be written to.
/// </summary>
[NotInParallel]
[Category("Integration")]
public class ReadOnlyDatabaseTests
{
    private const string _archiveKey = "db_archive01";
    private const string _mainKey = "db_main0001";

    private string _archivePath = null!;
    private ClipService _clips = null!;
    private Guid _clipId;
    private Collection _collection = null!;
    private CollectionService _collections = null!;
    private ClipMateConfiguration _configuration = null!;
    private IConfigurationService _configurationService = null!;
    private DatabaseManager _databaseManager = null!;
    private DatabaseContextFactory _factory = null!;
    private FolderService _folders = null!;
    private string _root = null!;
    private ServiceProvider _services = null!;

    [Before(Test)]
    public async Task SetupAsync()
    {
        _root = Path.Combine(Path.GetTempPath(), $"readonly_{Guid.NewGuid():N}");
        _archivePath = Path.Combine(_root, "archive", "clipmate.db");
        var mainPath = Path.Combine(_root, "main", "clipmate.db");
        Directory.CreateDirectory(Path.GetDirectoryName(_archivePath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(mainPath)!);

        _configuration = new ClipMateConfiguration
        {
            Databases =
            {
                [_archiveKey] = new DatabaseConfiguration { Name = "Archive", FilePath = _archivePath },
                [_mainKey] = new DatabaseConfiguration { Name = "Main", FilePath = mainPath },
            },
        };

        _configuration.Preferences.EnableCachedDatabaseWrites = false;
        _configurationService = A.Fake<IConfigurationService>();
        A.CallTo(() => _configurationService.Configuration).Returns(_configuration);
        A.CallTo(() => _configurationService.LoadAsync(A<CancellationToken>._)).Returns(_configuration);

        _services = new ServiceCollection().AddLogging().BuildServiceProvider();
        _factory = new DatabaseContextFactory(_services, _configurationService, NullLogger<DatabaseContextFactory>.Instance);
        _databaseManager = new DatabaseManager(_configurationService, _factory, NullLogger<DatabaseManager>.Instance, A.Fake<IMessenger>(),
            new DatabaseSchemaMigrationService());

        _collections = new CollectionService(_databaseManager, _factory, A.Fake<IConfigurationService>());
        _folders = new FolderService(_factory, _collections);
        _clips = new ClipService(_factory, new ClipStore(_factory, NullLogger<ClipStore>.Instance), _configurationService,
            new AesEncryptionService(), A.Fake<IDecryptedBlobCacheService>(), new RepositoryDatabases(_factory), A.Fake<IMessenger>(),
            NullLogger<ClipService>.Instance);

        // Filled while it can still be written to
        await _databaseManager.LoadAutoLoadDatabasesAsync();
        _collection = await _collections.CreateAsync("Inbox", null, _archiveKey);
        await _collections.CreateAsync("Inbox", null, _mainKey);
        _clipId = (await _clips.CreateAsync(_archiveKey, NewClip(_collection.Id))).Id;
        await _collections.SetActiveAsync(_collection.Id, _archiveKey);
        SqliteConnection.ClearAllPools();
        _configuration.Databases[_archiveKey].ReadOnly = true;
    }

    [After(Test)]
    public async Task CleanupAsync()
    {
        _databaseManager.Dispose();
        _factory.Dispose();
        await _services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var item in Directory.GetFiles(_root, "*.db", SearchOption.AllDirectories))
            DatabaseFileCleanup.Delete(item);

        Directory.Delete(_root, true);
    }

    [Test]
    public async Task EveryChange_IsRefusedAndLeavesTheFileAlone()
    {
        // Arrange
        var before = HashFile();
        var clip = (await _clips.GetByIdAsync(_archiveKey, _clipId))!;
        List<Guid> ids = [_clipId];
        var shortcuts = new ShortcutService(_databaseManager, NullLogger<ShortcutService>.Instance);
        var append = new ClipAppendService(_factory, _collections, _clips, A.Fake<ISoundService>(), NullLogger<ClipAppendService>.Instance);
        var maintenance = new DatabaseMaintenanceService(NullLogger<DatabaseMaintenanceService>.Instance);
        var archive = _configuration.Databases[_archiveKey];
        using var key = EncryptionKey.FromPassphrase("Read-Only-Passphrase!");

        var changes = new Dictionary<string, Func<Task>>
        {
            ["create clip"] = () => _clips.CreateAsync(_archiveKey, NewClip(_collection.Id)),
            ["update clip"] = () => _clips.UpdateAsync(_archiveKey, clip),
            ["delete clip"] = () => _clips.DeleteAsync(_archiveKey, _clipId),
            ["delete old clips"] = () => _clips.DeleteOlderThanAsync(_archiveKey, DateTime.MaxValue),
            ["convert file pointer"] = () => _clips.ConvertFilePointerToTextAsync(_archiveKey, _clipId),
            ["transform text"] = () => _clips.TransformTextAsync(_archiveKey, _clipId, p => p.ToUpperInvariant(), null),
            ["undo text change"] = () => _clips.RestoreTextAsync(_archiveKey, new ClipTextChange(_clipId, "before", null, null)),
            ["sort order"] = () => _clips.MoveClipSortOrderAsync(_archiveKey, _clipId, true),
            ["copy clip"] = () => _clips.CopyClipAsync(_archiveKey, _clipId, _collection.Id),
            ["move clip"] = () => _clips.MoveClipAsync(_archiveKey, _clipId, _collection.Id),
            ["move clips"] = () => _clips.MoveClipsToCollectionAsync(_archiveKey, ids, _collection.Id),
            ["trash clips"] = () => _clips.SoftDeleteClipsAsync(_archiveKey, ids),
            ["restore clips"] = () => _clips.RestoreClipsAsync(_archiveKey, ids, _collection.Id),
            ["copy in"] = () => _clips.CopyClipCrossDatabaseAsync(_mainKey, _clipId, _archiveKey, _collection.Id),
            ["move out"] = () => _clips.MoveClipCrossDatabaseAsync(_archiveKey, _clipId, _mainKey, _collection.Id),
            ["encrypt"] = () => _clips.EncryptClipsAsync(_archiveKey, ids, key),
            ["decrypt permanently"] = () => _clips.DecryptClipsAsync(_archiveKey, ids, key, true),
            ["create collection"] = () => _collections.CreateAsync("New"),
            ["create child collection"] = () => _collections.CreateAsync("New", null, _archiveKey),
            ["update collection"] = () => _collections.UpdateAsync(_collection),
            ["delete collection"] = () => _collections.DeleteAsync(_collection.Id),
            ["nest collection"] = () => _collections.NestCollectionsAsync([_collection.Id], null, _archiveKey),
            ["sort collection"] = () => _collections.SetSortAsync(_archiveKey, _collection.Id, new ClipListSort(ClipListColumn.Title, true)),
            ["move collection up"] = () => _collections.MoveCollectionUpAsync(_collection.Id, _archiveKey),
            ["move collection down"] = () => _collections.MoveCollectionDownAsync(_collection.Id, _archiveKey),
            ["arrange clips"] = () => _clips.PlaceClipsInSortOrderAsync(_archiveKey, ids, ids, true),
            ["resequence"] = () => _clips.ResequenceSortKeysAsync(_archiveKey, ids, 1000, 10),
            ["create folder"] = () => _folders.CreateAsync("New", _collection.Id),
            ["update folder"] = () => _folders.UpdateAsync(new Folder { Id = Guid.NewGuid(), Name = "New" }),
            ["delete folder"] = () => _folders.DeleteAsync(Guid.NewGuid()),
            ["set shortcut"] = () => shortcuts.UpdateClipShortcutAsync(_archiveKey, _clipId, ".a"),
            ["delete shortcut"] = () => shortcuts.DeleteAsync(_archiveKey, Guid.NewGuid()),
            ["delete clip's shortcut"] = () => shortcuts.DeleteByClipIdAsync(_archiveKey, _clipId),
            ["append"] = () => append.AppendClipsAsync([clip, clip], "\\n", false),
            ["append captured text"] = () => append.AppendCapturedTextAsync(_archiveKey, _clipId, "more", "\\n", false),
            ["empty trash"] = () => maintenance.EmptyTrashAsync(archive),
            ["repair"] = () => maintenance.RepairDatabaseAsync(archive),
            ["comprehensive repair"] = () => maintenance.ComprehensiveRepairDatabaseAsync(archive),
            ["restore"] = () => maintenance.RestoreDatabaseAsync(_archivePath, archive),
            ["new database id"] = () => new DatabaseIdService(_configurationService).AssignNewDatabaseIdAsync(_archivePath),
        };

        // Act & Assert
        foreach (var (name, change) in changes)
        {
            Exception? thrown = null;
            try
            {
                await change();
            }
            catch (Exception ex)
            {
                thrown = ex;
            }

            await Assert.That(thrown).IsTypeOf<InvalidOperationException>().Because($"'{name}' must be refused");
            await Assert.That(thrown!.Message).Contains(DatabaseMessages.ReadOnly).Because($"'{name}' must say why");
        }

        await Assert.That(HashFile()).IsEqualTo(before);
        await Assert.That(await _clips.GetByCollectionAsync(_mainKey, _collection.Id)).IsEmpty();
        await Assert.That(_collections.GetActiveDatabaseKey()).IsEqualTo(_archiveKey);
    }

    [Test]
    public async Task BackgroundCleanup_SkipsIt()
    {
        // Arrange: far past every limit
        var before = HashFile();
        var retention = new RetentionEnforcementService(_factory, NullLogger<IRetentionEnforcementService>.Instance);
        var maintenance = new DatabaseMaintenanceService(NullLogger<DatabaseMaintenanceService>.Instance);
        _configuration.Databases[_archiveKey].PurgeDays = 1;

        // Act
        var trimmed = await retention.EnforceAllCollectionsAsync(_archiveKey) + await retention.EnforceRetentionAsync(_archiveKey, _collection.Id);
        var purged = await maintenance.RunCleanupAsync(_configuration.Databases[_archiveKey]);

        // Assert
        await Assert.That(trimmed + purged).IsEqualTo(0);
        await Assert.That(HashFile()).IsEqualTo(before);
    }

    [Test]
    public async Task Clips_CanStillBeReadAndCopiedOut()
    {
        // Arrange
        var target = (await _collections.GetAllByDatabaseKeyAsync(_mainKey)).Single();

        // Act
        var copy = await _clips.CopyClipCrossDatabaseAsync(_archiveKey, _clipId, _mainKey, target.Id);

        // Assert
        await _clips.LoadBlobDataAsync(_mainKey, copy);
        await Assert.That(copy.TextContent).IsEqualTo("Kept text");
        await Assert.That(await _clips.GetByIdAsync(_archiveKey, _clipId)).IsNotNull();
    }

    [Test]
    public async Task SqlWindow_ReadsButNeverWrites()
    {
        // Arrange: opened by key, as Tools > SQL does for the active database
        await using var sql = new SqlMaintenanceServiceFactory(_factory, NullLoggerFactory.Instance).Create(_archiveKey);

        // Act
        var result = await sql.ExecuteQueryAsync("SELECT Title FROM Clips");

        // Assert
        await Assert.That(result.RowCount).IsEqualTo(1);
        await Assert.That(async () => await sql.BeginTransactionAsync()).Throws<InvalidOperationException>().WithMessage(DatabaseMessages.ReadOnly);
        await Assert.That(async () => await sql.ExecuteNonQueryAsync("DELETE FROM Clips")).Throws<InvalidOperationException>()
            .WithMessage(DatabaseMessages.ReadOnly);

        // A change dressed up as a query gets past the check, and SQLite itself refuses it
        await Assert.That(async () => await sql.ExecuteQueryAsync("DELETE FROM Clips")).Throws<SqliteException>();
        await Assert.That(await _clips.GetByIdAsync(_archiveKey, _clipId)).IsNotNull();
    }

    [Test]
    public async Task Capture_GoesToTheFirstWritableDatabase()
    {
        // Arrange
        var resolver = new CaptureTargetResolver(_collections, _folders, _factory, _configurationService, NullLogger<CaptureTargetResolver>.Instance);

        // Act
        var target = await resolver.ResolveAsync();

        // Assert
        await Assert.That(target!.DatabaseKey).IsEqualTo(_mainKey);
        await Assert.That(target.Collection.Title).IsEqualTo("Inbox");
        await Assert.That(target.Collection.Id).IsNotEqualTo(_collection.Id);
    }

    [Test]
    public async Task Capture_AfterTheDailyOfflineTime_StillFindsTheWritableDatabase()
    {
        // Arrange: going offline closes every database until the next capture
        foreach (var item in _factory.GetLoadedDatabasePaths().ToList())
            _factory.CloseDatabase(item);

        var resolver = new CaptureTargetResolver(_collections, _folders, _factory, _configurationService, NullLogger<CaptureTargetResolver>.Instance);

        // Act
        var target = await resolver.ResolveAsync();

        // Assert
        await Assert.That(target!.DatabaseKey).IsEqualTo(_mainKey);
    }

    [Test]
    public async Task OpeningOneFromAnOlderVersion_LeavesItsSchemaAlone()
    {
        // Arrange: a column this version has is missing
        await ExecuteAsync("DROP INDEX IX_Collections_Favorite; ALTER TABLE Collections DROP COLUMN Favorite");
        var before = HashFile();
        var logger = A.Fake<ILogger<DatabaseSchemaMigrationService>>();
        using var manager = new DatabaseManager(_configurationService, _factory, NullLogger<DatabaseManager>.Instance, A.Fake<IMessenger>(),
            new DatabaseSchemaMigrationService(logger));

        // Act
        var loaded = await manager.LoadDatabaseAsync(_archiveKey);

        // Assert
        await Assert.That(loaded).IsTrue();
        await Assert.That(HashFile()).IsEqualTo(before);
        A.CallTo(logger).Where(p => p.Method.Name == "Log" && p.GetArgument<LogLevel>(0) == LogLevel.Warning).MustHaveHappened();
    }

    [Test]
    public async Task OpeningAMissingOne_DoesNotCreateIt()
    {
        // Arrange
        var missing = Path.Combine(_root, "missing.db");
        _configuration.Databases["db_missing1"] = new DatabaseConfiguration { Name = "Missing", FilePath = missing, ReadOnly = true };

        // Act
        await using var context = _factory.CreateContext(missing);

        // Assert
        await Assert.That(async () => await context.Clips.CountAsync()).Throws<SqliteException>();
        await Assert.That(File.Exists(missing)).IsFalse();
    }

    private static Clip NewClip(Guid collectionId) =>
        new()
        {
            Type = ClipType.Text,
            Title = "Kept",
            TextContent = "Kept text",
            ContentHash = Guid.NewGuid().ToString("N"),
            CapturedAt = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
            CollectionId = collectionId,
        };

    private string HashFile()
    {
        // Pooled connections keep the file locked
        SqliteConnection.ClearAllPools();
        return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(_archivePath)));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={_archivePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
