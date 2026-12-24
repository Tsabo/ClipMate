using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data;
using ClipMate.Data.Repositories;
using ClipMate.Data.Services;
using FakeItEasy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ClipMate.Tests.Integration.Services;

/// <summary>
/// <see cref="CollectionService" /> queries against a real SQLite database, where a filter EF can't translate fails.
/// </summary>
public class CollectionServiceDatabaseTests
{
    private const string _databaseKey = "db_work";
    private readonly ClipMateConfiguration _configuration = new();
    private SqliteConnection _connection = null!;
    private DbContextOptions<ClipMateDbContext> _options = null!;

    [Before(Test)]
    public async Task SetupAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _options = new DbContextOptionsBuilder<ClipMateDbContext>().UseSqlite(_connection).Options;

        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync();
    }

    [After(Test)]
    public async Task CleanupAsync() => await _connection.DisposeAsync();

    private ClipMateDbContext CreateContext() => new(_options);

    private IConfigurationService CreateConfigurationService()
    {
        var configurationService = A.Fake<IConfigurationService>();
        A.CallTo(() => configurationService.Configuration).Returns(_configuration);
        return configurationService;
    }

    private CollectionService CreateCollectionService()
    {
        var databaseManager = A.Fake<IDatabaseManager>();
        A.CallTo(() => databaseManager.CreateDatabaseContext(_databaseKey)).ReturnsLazily(CreateContext);
        return new CollectionService(databaseManager, A.Fake<IDatabaseContextFactory>(), CreateConfigurationService());
    }

    private async Task<Collection> AddAsync(string title, int sortKey, Guid? parentId = null,
        CollectionLmType lmType = CollectionLmType.Normal, CollectionListType listType = CollectionListType.Normal, bool favorite = false)
    {
        var collection = new Collection
        {
            Id = Guid.NewGuid(),
            Title = title,
            SortKey = sortKey,
            ParentId = parentId,
            LmType = lmType,
            ListType = listType,
            Favorite = favorite,
            CreatedAt = DateTime.UtcNow,
        };

        await using var context = CreateContext();
        context.Collections.Add(collection);
        await context.SaveChangesAsync();
        return collection;
    }

    private async Task<string> TopLevelOrderAsync()
    {
        await using var context = CreateContext();
        var collections = await context.Collections.ToListAsync();
        return string.Join(", ", collections
            .Where(p => !p.IsVirtual && p.ParentId == null)
            .OrderBy(p => p.SortKey)
            .ThenBy(p => p.Title, StringComparer.Ordinal)
            .Select(p => p.Title));
    }

    private async Task<int> SortKeyOfAsync(Guid id)
    {
        await using var context = CreateContext();
        return (await context.Collections.SingleAsync(p => p.Id == id)).SortKey;
    }

    [Test]
    public async Task MoveCollectionDownAsync_MiddleCollection_SwapsWithTheNextOne()
    {
        // Arrange
        var inbox = await AddAsync("InBox", 100);
        await AddAsync("Safe", 200);
        await AddAsync("Overflow", 300);

        // Act
        var moved = await CreateCollectionService().MoveCollectionDownAsync(inbox.Id, _databaseKey);

        // Assert
        await Assert.That(moved).IsTrue();
        await Assert.That(await TopLevelOrderAsync()).IsEqualTo("Safe, InBox, Overflow");
    }

    [Test]
    public async Task MoveCollectionUpAsync_MiddleCollection_SwapsWithThePreviousOne()
    {
        // Arrange
        await AddAsync("InBox", 100);
        var safe = await AddAsync("Safe", 200);
        await AddAsync("Overflow", 300);

        // Act
        var moved = await CreateCollectionService().MoveCollectionUpAsync(safe.Id, _databaseKey);

        // Assert
        await Assert.That(moved).IsTrue();
        await Assert.That(await TopLevelOrderAsync()).IsEqualTo("Safe, InBox, Overflow");
    }

    [Test]
    public async Task MoveCollectionDownAsync_FolderAndVirtualCollectionInBetween_SwapsWithTheNextTopLevelCollection()
    {
        // Arrange
        var inbox = await AddAsync("InBox", 100);
        var folder = await AddAsync("Letters", 150, inbox.Id, CollectionLmType.Folder);
        var today = await AddAsync("Today", 160, listType: CollectionListType.Smart);
        await AddAsync("Safe", 200);

        // Act
        var moved = await CreateCollectionService().MoveCollectionDownAsync(inbox.Id, _databaseKey);

        // Assert
        await Assert.That(moved).IsTrue();
        await Assert.That(await TopLevelOrderAsync()).IsEqualTo("Safe, InBox");
        await Assert.That(await SortKeyOfAsync(folder.Id)).IsEqualTo(150);
        await Assert.That(await SortKeyOfAsync(today.Id)).IsEqualTo(160);
    }

    [Test]
    public async Task MoveCollectionDownAsync_LastCollection_ReturnsFalse()
    {
        // Arrange
        await AddAsync("InBox", 100);
        var safe = await AddAsync("Safe", 200);

        // Act
        var moved = await CreateCollectionService().MoveCollectionDownAsync(safe.Id, _databaseKey);

        // Assert
        await Assert.That(moved).IsFalse();
        await Assert.That(await TopLevelOrderAsync()).IsEqualTo("InBox, Safe");
    }

    [Test]
    public async Task MoveCollectionDownAsync_TiedSortKeys_RenumbersAndMoves()
    {
        // Arrange
        var alpha = await AddAsync("Alpha", 100);
        await AddAsync("Beta", 100);
        await AddAsync("Gamma", 100);

        // Act
        var moved = await CreateCollectionService().MoveCollectionDownAsync(alpha.Id, _databaseKey);

        // Assert
        await Assert.That(moved).IsTrue();
        await Assert.That(await TopLevelOrderAsync()).IsEqualTo("Beta, Alpha, Gamma");
    }

    [Test]
    public async Task ReorderCollectionsAsync_DropAfterTarget_MovesOnlyTopLevelCollections()
    {
        // Arrange
        var inbox = await AddAsync("InBox", 100);
        var folder = await AddAsync("Letters", 150, inbox.Id, CollectionLmType.Folder);
        var safe = await AddAsync("Safe", 200);
        await AddAsync("Overflow", 300);

        // Act
        await CreateCollectionService().ReorderCollectionsAsync([inbox.Id], safe.Id, true, _databaseKey);

        // Assert
        await Assert.That(await TopLevelOrderAsync()).IsEqualTo("Safe, InBox, Overflow");
        await Assert.That(await SortKeyOfAsync(folder.Id)).IsEqualTo(150);
    }

    [Test]
    public async Task MoveCollectionDownAsync_NestedCollection_SwapsWithTheNextOneInTheSameFolder()
    {
        // Arrange
        var folder = await AddAsync("Projects", 100, lmType: CollectionLmType.Folder);
        var alpha = await AddAsync("Alpha", 100, folder.Id);
        var other = await AddAsync("Safe", 150);
        var beta = await AddAsync("Beta", 200, folder.Id);

        // Act
        var moved = await CreateCollectionService().MoveCollectionDownAsync(alpha.Id, _databaseKey);

        // Assert
        await Assert.That(moved).IsTrue();
        await Assert.That(await SortKeyOfAsync(alpha.Id)).IsEqualTo(200);
        await Assert.That(await SortKeyOfAsync(beta.Id)).IsEqualTo(100);
        await Assert.That(await SortKeyOfAsync(other.Id)).IsEqualTo(150);
    }

    [Test]
    public async Task ReorderCollectionsAsync_TargetInAFolder_MovesTheCollectionIntoTheFolder()
    {
        // Arrange
        var folder = await AddAsync("Projects", 100, lmType: CollectionLmType.Folder);
        var alpha = await AddAsync("Alpha", 100, folder.Id);
        var safe = await AddAsync("Safe", 200);

        // Act: the folder itself is dropped too, but can't go inside itself
        await CreateCollectionService().ReorderCollectionsAsync([safe.Id, folder.Id], alpha.Id, false, _databaseKey);

        // Assert
        await using var context = CreateContext();
        var collections = await context.Collections.ToDictionaryAsync(p => p.Id);
        await Assert.That(collections[safe.Id].ParentId).IsEqualTo(folder.Id);
        await Assert.That(collections[safe.Id].SortKey).IsLessThan(collections[alpha.Id].SortKey);
        await Assert.That(collections[folder.Id].ParentId).IsNull();
    }

    [Test]
    public async Task NestCollectionsAsync_InAnotherCollection_GoesAfterTheOnesThere()
    {
        // Arrange: Safe is of the Folder type in every new database
        var inbox = await AddAsync("InBox", 100);
        var letters = await AddAsync("Letters", 500, inbox.Id);
        var safe = await AddAsync("Safe", 200, lmType: CollectionLmType.Folder);

        // Act
        var moved = await CreateCollectionService().NestCollectionsAsync([safe.Id], inbox.Id, _databaseKey);

        // Assert
        await Assert.That(moved).IsEqualTo(1);
        await using var context = CreateContext();
        var nested = (await context.Collections.FindAsync(safe.Id))!;
        await Assert.That(nested.ParentId).IsEqualTo(inbox.Id);
        await Assert.That(nested.ParentGuid).IsEqualTo(inbox.Id);
        await Assert.That(nested.SortKey).IsGreaterThan(letters.SortKey);

        // As a folder, it would no longer show its clips
        await Assert.That(CollectionEntry.From(nested).Kind).IsEqualTo(CollectionEntryKind.Collection);
    }

    [Test]
    public async Task NestCollectionsAsync_OnTheDatabase_TakesTheCollectionOut()
    {
        // Arrange
        var inbox = await AddAsync("InBox", 100);
        var letters = await AddAsync("Letters", 100, inbox.Id);

        // Act
        await CreateCollectionService().NestCollectionsAsync([letters.Id], null, _databaseKey);

        // Assert
        await Assert.That(await TopLevelOrderAsync()).IsEqualTo("InBox, Letters");
    }

    [Test]
    public async Task NestCollectionsAsync_InItselfOrAVirtualOrReadOnlyCollection_ChangesNothing()
    {
        // Arrange
        var inbox = await AddAsync("InBox", 100);
        var letters = await AddAsync("Letters", 100, inbox.Id);
        var deep = await AddAsync("Deep", 100, letters.Id);
        var today = await AddAsync("Today", 900, lmType: CollectionLmType.Virtual);
        var kept = await AddAsync("Kept", 300);
        await using (var context = CreateContext())
            await context.Collections.Where(p => p.Id == kept.Id).ExecuteUpdateAsync(p => p.SetProperty(q => q.ReadOnly, true));

        var service = CreateCollectionService();

        // Act
        var moved = await service.NestCollectionsAsync([inbox.Id], inbox.Id, _databaseKey) +
                    await service.NestCollectionsAsync([inbox.Id], deep.Id, _databaseKey) +
                    await service.NestCollectionsAsync([inbox.Id], today.Id, _databaseKey) +
                    await service.NestCollectionsAsync([inbox.Id], kept.Id, _databaseKey) +
                    await service.NestCollectionsAsync([inbox.Id], Guid.NewGuid(), _databaseKey);

        // Assert
        await Assert.That(moved).IsEqualTo(0);
        await using var after = CreateContext();
        await Assert.That((await after.Collections.FindAsync(inbox.Id))!.ParentId).IsNull();
    }

    [Test]
    public async Task DeleteAsync_CollectionWithNestedOnes_DeletesThemAndSendsTheirClipsToTheTrashcan()
    {
        // Arrange
        var folder = await AddAsync("Projects", 100, lmType: CollectionLmType.Folder);
        var alpha = await AddAsync("Alpha", 100, folder.Id);
        var deep = await AddAsync("Deep", 100, alpha.Id);
        var safe = await AddAsync("Safe", 200);
        await using (var context = CreateContext())
        {
            context.Clips.AddRange(new Clip { Id = Guid.NewGuid(), CollectionId = deep.Id, Title = "Deep clip", ContentHash = "1" },
                new Clip { Id = Guid.NewGuid(), CollectionId = folder.Id, Title = "Own clip", ContentHash = "3" },
                new Clip { Id = Guid.NewGuid(), CollectionId = safe.Id, Title = "Safe clip", ContentHash = "2" });

            await context.SaveChangesAsync();
        }

        var service = await CreateServiceWithActiveAsync(folder.Id);

        // Act
        await service.DeleteAsync(folder.Id);

        // Assert
        await using var result = CreateContext();
        await Assert.That((await result.Collections.SingleAsync()).Id).IsEqualTo(safe.Id);
        await Assert.That((await result.Clips.SingleAsync(p => !p.Del)).Title).IsEqualTo("Safe clip");
        var trash = await result.Clips.Where(p => p.Del).ToListAsync();
        await Assert.That(string.Join(", ", trash.Select(p => p.Title).Order())).IsEqualTo("Deep clip, Own clip");
        await Assert.That(trash.All(p => p.DelDate != null && p.CollectionId == null)).IsTrue();
    }

    [Test]
    public async Task DeleteAsync_ReadOnlyCollectionInside_IsRefusedAndChangesNothing()
    {
        // Arrange
        var folder = await AddAsync("Projects", 100, lmType: CollectionLmType.Folder);
        var alpha = await AddAsync("Alpha", 100, folder.Id);
        var kept = await AddAsync("Kept", 100, alpha.Id);
        await using (var context = CreateContext())
        {
            (await context.Collections.SingleAsync(p => p.Id == kept.Id)).ReadOnly = true;
            context.Clips.Add(new Clip { Id = Guid.NewGuid(), CollectionId = folder.Id, Title = "Own clip", ContentHash = "1" });
            await context.SaveChangesAsync();
        }

        var service = await CreateServiceWithActiveAsync(folder.Id);

        // Act / Assert
        await Assert.That(async () => await service.DeleteAsync(folder.Id)).Throws<InvalidOperationException>().WithMessageContaining("'Kept'");
        await using var result = CreateContext();
        await Assert.That(await result.Collections.CountAsync()).IsEqualTo(3);
        await Assert.That(await result.Clips.CountAsync(p => !p.Del)).IsEqualTo(1);
    }

    private async Task<CollectionService> CreateServiceWithActiveAsync(Guid collectionId)
    {
        var databaseManager = A.Fake<IDatabaseManager>();
        A.CallTo(() => databaseManager.CreateDatabaseContext(_databaseKey)).ReturnsLazily(CreateContext);
        var factory = A.Fake<IDatabaseContextFactory>();
        A.CallTo(() => factory.GetCollectionRepository(_databaseKey)).ReturnsLazily(() => new CollectionRepository(CreateContext()));
        var service = new CollectionService(databaseManager, factory, CreateConfigurationService());
        await service.SetActiveAsync(collectionId, _databaseKey);
        return service;
    }

    [Test]
    public async Task SetSortAsync_OneCollection_IsRememberedForThatOneOnly()
    {
        // Arrange
        var inbox = await AddAsync("InBox", 100);
        var safe = await AddAsync("Safe", 200);
        var service = CreateCollectionService();
        var byTitle = new ClipListSort(ClipListColumn.Title, true);

        // Act
        await service.SetSortAsync(_databaseKey, inbox.Id, byTitle);

        // Assert
        await Assert.That(await service.GetSortAsync(_databaseKey, inbox.Id)).IsEqualTo(byTitle);
        await Assert.That(await service.GetSortAsync(_databaseKey, safe.Id)).IsEqualTo(ClipListSort.Default);

        await using var context = CreateContext();
        var stored = (await context.Collections.FindAsync(inbox.Id))!;
        await Assert.That(stored.Title).IsEqualTo("InBox");
        await Assert.That(stored.SortKey).IsEqualTo(100);
    }

    [Test]
    public async Task GetSortAsync_VirtualCollectionNeverSortedOrNoCollection_IsNull()
    {
        // Arrange: a virtual collection's query can have its own order
        var today = await AddAsync("Today", 100, lmType: CollectionLmType.Virtual);
        var service = CreateCollectionService();

        // Act and assert
        await Assert.That(await service.GetSortAsync(_databaseKey, today.Id)).IsNull();
        await Assert.That(await service.GetSortAsync(_databaseKey, Guid.NewGuid())).IsNull();
    }

    [Test]
    public async Task CreateAsync_NewCollection_StoresClipMate7sDefaultSort() =>
        await Assert.That((await CreateCollectionService().CreateAsync("Notes", null, _databaseKey)).SortColumn).IsEqualTo(-2);

    [Test]
    public async Task CreateAsync_WithParent_GoesAfterTheLastNonVirtualSibling()
    {
        // Arrange
        await AddAsync("InBox", 100);
        await AddAsync("Today", 900, lmType: CollectionLmType.Virtual);

        // Act
        var created = await CreateCollectionService().CreateAsync("Notes", null, _databaseKey);

        // Assert
        await Assert.That(created.SortKey).IsEqualTo(110);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CreateAsync_AcceptsNewClipsAsTheOptionSaysAndNoDuplicates(bool acceptNewClips)
    {
        // Arrange
        _configuration.Preferences.DefaultAcceptClipsFromClipboard = acceptNewClips;

        // Act
        var created = await CreateCollectionService().CreateAsync("Notes", null, _databaseKey);

        // Assert
        await Assert.That(created.AcceptNewClips).IsEqualTo(acceptNewClips);
        await Assert.That(created.AcceptDuplicates).IsFalse();
    }

    [Test]
    public async Task GetByNameAsync_VirtualCollectionWithThatName_IsSkipped()
    {
        // Arrange
        await AddAsync("Notes", 100, listType: CollectionListType.Smart);
        var notes = await AddAsync("Notes", 200);

        // Act
        var found = await CreateCollectionService().GetByNameAsync("Notes", _databaseKey);

        // Assert
        await Assert.That(found?.Id).IsEqualTo(notes.Id);
    }
}
