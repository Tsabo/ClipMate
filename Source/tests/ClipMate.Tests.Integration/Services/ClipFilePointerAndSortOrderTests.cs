using System.Text.Json;
using ClipMate.Core.Constants;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data;
using ClipMate.Data.Repositories;
using ClipMate.Data.Services;
using ClipMate.Tests.Integration.Fakes;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using FakeItEasy;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClipMate.Tests.Integration.Services;

/// <summary>
/// Integration tests for converting Files clips to text (Edit > Convert File Pointer To Text)
/// and for manually reordering clips via SortKey (Move To Top/Bottom Of Sort Order).
/// </summary>
public class ClipFilePointerAndSortOrderTests : IntegrationTestBase
{
    private const string _testDatabaseKey = "db_test0001";

    [Test]
    public async Task CreateAsync_AfterClipsWereDeletedForGood_GoesAboveTheClipsLeft()
    {
        // Arrange: the number of clips alone would give the new clip a sort key below the clips left
        var service = CreateClipService();
        var clips = new List<Clip>();
        for (var i = 0; i < 6; i++)
            clips.Add(await CreateTextClipAsync(service, $"Clip {i}"));

        foreach (var item in clips.Take(3))
            await service.DeleteAsync(_testDatabaseKey, item.Id);

        // Act
        var added = await CreateTextClipAsync(service, "New");

        // Assert
        await Assert.That(added.SortKey).IsGreaterThan(clips.Max(p => p.SortKey));
    }

    [Test]
    [Arguments(int.MaxValue)]
    [Arguments(-100)]
    public async Task CreateAsync_AfterAClipWasGivenItsOwnSortKey_ContinuesFromTheOthers(int ownSortKey)
    {
        // Arrange: a very high sort key keeps a clip at the top (manual, Sorting Clips), so new clips stay below it
        var service = CreateClipService();
        var clips = new List<Clip>();
        for (var i = 0; i < 4; i++)
            clips.Add(await CreateTextClipAsync(service, $"Clip {i}"));

        await service.ResequenceSortKeysAsync(_testDatabaseKey, [clips[^1].Id], ownSortKey, 1);

        // Act
        var added = await CreateTextClipAsync(service, "New");

        // Assert
        await Assert.That(added.SortKey).IsGreaterThan(clips[2].SortKey);
        await Assert.That(added.SortKey).IsLessThan(10_000);
    }

    [Test]
    public async Task MoveClipCrossDatabaseAsync_ClipWithASource_KeepsItsTitleAndSource()
    {
        // Arrange
        var service = CreateClipService();
        var clip = await CreateTextClipAsync(service, "Moved");
        var collection = new Collection { Id = Guid.NewGuid(), Title = "Safe" };
        DbContext.Collections.Add(collection);
        await DbContext.SaveChangesAsync();
        clip.CustomTitle = true;
        clip.SourceUrl = "https://example.com/";
        await service.UpdateAsync(_testDatabaseKey, clip);

        // Act
        var moved = await service.MoveClipCrossDatabaseAsync(_testDatabaseKey, clip.Id, _testDatabaseKey, collection.Id);

        // Assert
        var stored = (await service.GetByIdAsync(_testDatabaseKey, moved.Id))!;
        await Assert.That(stored.Title).IsEqualTo(clip.Title);
        await Assert.That(stored.CustomTitle).IsTrue();
        await Assert.That(stored.SourceUrl).IsEqualTo("https://example.com/");
    }

    [Test]
    public async Task PlaceClipsInSortOrderAsync_ClipDroppedBetweenTwoOthers_IsSavedBetweenTheirSortKeys()
    {
        // Arrange: 100, 200 and 300
        var service = CreateClipService();
        var first = await CreateTextClipAsync(service, "First");
        var second = await CreateTextClipAsync(service, "Second");
        var third = await CreateTextClipAsync(service, "Third");

        // Act: the list, sorted descending, has a clip deleted since it was shown
        await service.PlaceClipsInSortOrderAsync(_testDatabaseKey, [Guid.NewGuid(), second.Id, third.Id, first.Id], [third.Id], false);

        // Assert
        await Assert.That((await service.GetByIdAsync(_testDatabaseKey, third.Id))!.SortKey).IsEqualTo(150);
        await Assert.That((await service.GetByIdAsync(_testDatabaseKey, second.Id))!.SortKey).IsEqualTo(200);
        await Assert.That((await service.GetByIdAsync(_testDatabaseKey, first.Id))!.SortKey).IsEqualTo(100);
    }

    private static Task<Clip> CreateTextClipAsync(IClipService service, string text) => service.CreateAsync(_testDatabaseKey, new Clip
    {
        Type = ClipType.Text,
        TextContent = text,
        ContentHash = text,
        CapturedAt = DateTimeOffset.Now,
    });

    [Test]
    public async Task ConvertFilePointerToTextAsync_WithFilesClipAndExistingTextBlob_ShouldSwitchToTextType()
    {
        // Arrange
        var clipService = CreateClipService();
        var filePaths = new List<string> { @"C:\Docs\hello.txt", @"C:\Docs\world.txt" };
        var filePathsJson = JsonSerializer.Serialize(filePaths);
        var clip = new Clip
        {
            Type = ClipType.Files,
            FilePathsJson = filePathsJson,
            FileDropEffect = 1,
            TextContent = string.Join(Environment.NewLine, filePaths),
            ContentHash = "files_hash_1",
            CapturedAt = DateTime.UtcNow,
        };

        var savedClip = await clipService.CreateAsync(_testDatabaseKey, clip);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await clipService.ConvertFilePointerToTextAsync(_testDatabaseKey, savedClip.Id);
        await DbContext.SaveChangesAsync();

        // Assert
        await Assert.That(result).IsTrue();

        var retrievedClip = await clipService.GetByIdAsync(_testDatabaseKey, savedClip.Id);
        await Assert.That(retrievedClip).IsNotNull();
        await Assert.That(retrievedClip!.Type).IsEqualTo(ClipType.Text);
        await Assert.That(retrievedClip.HasFiles).IsFalse();
        await Assert.That(retrievedClip.HasText).IsTrue();

        var formats = await clipService.GetClipFormatsAsync(_testDatabaseKey, savedClip.Id);
        await Assert.That(formats.Any(p => p.FormatName == Formats.HDrop.Name)).IsFalse();
        await Assert.That(formats.Any(p => p.FormatName == Formats.PreferredDropEffect.Name)).IsFalse();
        await Assert.That(formats.Any(p => p.FormatName == Formats.UnicodeText.Name)).IsTrue();
    }

    [Test]
    public async Task ConvertFilePointerToTextAsync_WithoutExistingTextBlob_ShouldDeriveTextFromFilePaths()
    {
        // Arrange - simulates a Files clip captured with AutoExpandHdropFilePointers off and no search text stored
        var clipService = CreateClipService();
        var filePaths = new List<string> { @"C:\Docs\only-file.txt" };
        var clip = new Clip
        {
            Type = ClipType.Files,
            FilePathsJson = JsonSerializer.Serialize(filePaths),
            ContentHash = "files_hash_2",
            CapturedAt = DateTime.UtcNow,
        };

        var savedClip = await clipService.CreateAsync(_testDatabaseKey, clip);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await clipService.ConvertFilePointerToTextAsync(_testDatabaseKey, savedClip.Id);
        await DbContext.SaveChangesAsync();

        // Assert
        await Assert.That(result).IsTrue();

        var formats = await clipService.GetClipFormatsAsync(_testDatabaseKey, savedClip.Id);
        await Assert.That(formats.Any(p => p.FormatName == Formats.UnicodeText.Name)).IsTrue();
    }

    [Test]
    public async Task CreateAsync_TextClipWithFileListAndDropEffect_RestoresBothWhenContentIsLoaded()
    {
        // Arrange - a Text clip that kept the file list of a cut in Explorer
        var clipService = CreateClipService();
        var filePathsJson = JsonSerializer.Serialize(new List<string> { @"C:\Docs\moved.txt" });
        var clip = new Clip
        {
            Type = ClipType.Text,
            TextContent = @"C:\Docs\moved.txt",
            FilePathsJson = filePathsJson,
            FileDropEffect = 2,
            ContentHash = "files_hash_3",
            CapturedAt = DateTime.UtcNow,
        };

        // Act
        var savedClip = await clipService.CreateAsync(_testDatabaseKey, clip);
        await DbContext.SaveChangesAsync();

        var formats = DbContext.ClipData.Where(p => p.ClipId == savedClip.Id).ToList();
        var binaryBlobs = DbContext.BlobBlob.Where(p => p.ClipId == savedClip.Id).ToList();
        var textBlobs = DbContext.BlobTxt.Where(p => p.ClipId == savedClip.Id).ToList();
        var loaded = new Clip { Id = savedClip.Id, Type = ClipType.Text };
        new ClipContent(savedClip, formats, textBlobs, [], [], binaryBlobs).PopulateContent(loaded);

        // Assert
        await Assert.That(formats.Any(p => p.FormatName == Formats.PreferredDropEffect.Name)).IsTrue();
        await Assert.That(loaded.FilePathsJson).IsEqualTo(filePathsJson);
        await Assert.That(loaded.FileDropEffect).IsEqualTo(2);
        await Assert.That(loaded.TextContent).IsEqualTo(@"C:\Docs\moved.txt");
    }

    [Test]
    public async Task CreateAsync_FilesClipWithoutDropEffect_StoresNoDropEffectFormat()
    {
        var clipService = CreateClipService();
        var savedClip = await clipService.CreateAsync(_testDatabaseKey, new Clip
        {
            Type = ClipType.Files,
            FilePathsJson = JsonSerializer.Serialize(new List<string> { @"C:\Docs\copied.txt" }),
            ContentHash = "files_hash_4",
            CapturedAt = DateTime.UtcNow,
        });

        await DbContext.SaveChangesAsync();

        var formats = DbContext.ClipData.Where(p => p.ClipId == savedClip.Id).ToList();
        await Assert.That(formats.Any(p => p.FormatName == Formats.PreferredDropEffect.Name)).IsFalse();
        await Assert.That(formats.Any(p => p.FormatName == Formats.HDrop.Name)).IsTrue();
    }

    [Test]
    public async Task ConvertFilePointerToTextAsync_WithNonFilesClip_ShouldReturnFalse()
    {
        // Arrange
        var clipService = CreateClipService();
        var clip = new Clip
        {
            Type = ClipType.Text,
            TextContent = "Just text",
            ContentHash = "text_hash_1",
            CapturedAt = DateTime.UtcNow,
        };

        var savedClip = await clipService.CreateAsync(_testDatabaseKey, clip);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await clipService.ConvertFilePointerToTextAsync(_testDatabaseKey, savedClip.Id);

        // Assert
        await Assert.That(result).IsFalse();
    }

    [Test]
    [Arguments(10000, -10, 10000, 9990)]
    [Arguments(5, 100, 5, 105)]
    public async Task ResequenceSortKeysAsync_NumbersTheClipsInTheOrderGiven_AndNoOthers(int start, int step, int expectedFirst, int expectedSecond)
    {
        // Arrange - given in another order than their sort keys
        var clipService = CreateClipService();
        var other = await CreateTextClipAsync("other");
        var second = await CreateTextClipAsync("second");
        var first = await CreateTextClipAsync("first");
        var otherSortKey = other.SortKey;

        // Act
        var count = await clipService.ResequenceSortKeysAsync(_testDatabaseKey, [first.Id, second.Id], start, step);

        // Assert
        await Assert.That(count).IsEqualTo(2);
        await Assert.That((await DbContext.Clips.FindAsync(first.Id))!.SortKey).IsEqualTo(expectedFirst);
        await Assert.That((await DbContext.Clips.FindAsync(second.Id))!.SortKey).IsEqualTo(expectedSecond);
        await Assert.That((await DbContext.Clips.FindAsync(other.Id))!.SortKey).IsEqualTo(otherSortKey);
    }

    [Test]
    public async Task ResequenceSortKeysAsync_OutOfRange_ChangesNothing()
    {
        // Arrange
        var first = await CreateTextClipAsync("first");
        var second = await CreateTextClipAsync("second");
        var sortKey = first.SortKey;

        // Act & Assert
        await Assert.That(() => CreateClipService().ResequenceSortKeysAsync(_testDatabaseKey, [first.Id, second.Id], int.MaxValue, 1)).Throws<OverflowException>();
        await Assert.That((await DbContext.Clips.FindAsync(first.Id))!.SortKey).IsEqualTo(sortKey);
    }

    [Test]
    public async Task CreateAsync_EmptyTextClip_HasATextFormatToTypeInto()
    {
        // Act - as Create New, Empty Clip does
        var clip = await CreateTextClipAsync(string.Empty);

        // Assert
        var formats = DbContext.ClipData.Where(p => p.ClipId == clip.Id).ToList();
        await Assert.That(formats).Count().IsEqualTo(1);
        await Assert.That(formats[0].StorageType).IsEqualTo(StorageType.Text);
        await Assert.That(DbContext.BlobTxt.Single(p => p.ClipDataId == formats[0].Id).Data).IsEmpty();
    }

    private Task<Clip> CreateTextClipAsync(string text) =>
        CreateClipService().CreateAsync(_testDatabaseKey, new Clip { Type = ClipType.Text, TextContent = text, ContentHash = text, CapturedAt = DateTime.UtcNow });

    [Test]
    public async Task MoveClipSortOrderAsync_ToTop_ShouldExceedAllSiblingSortKeys()
    {
        // Arrange
        var clipService = CreateClipService();
        var collectionId = Guid.NewGuid();

        var first = await clipService.CreateAsync(_testDatabaseKey, new Clip
        {
            Type = ClipType.Text,
            TextContent = "First",
            ContentHash = "sort_hash_1",
            CollectionId = collectionId,
            CapturedAt = DateTime.UtcNow,
        });

        var second = await clipService.CreateAsync(_testDatabaseKey, new Clip
        {
            Type = ClipType.Text,
            TextContent = "Second",
            ContentHash = "sort_hash_2",
            CollectionId = collectionId,
            CapturedAt = DateTime.UtcNow,
        });

        var third = await clipService.CreateAsync(_testDatabaseKey, new Clip
        {
            Type = ClipType.Text,
            TextContent = "Third",
            ContentHash = "sort_hash_3",
            CollectionId = collectionId,
            CapturedAt = DateTime.UtcNow,
        });

        await DbContext.SaveChangesAsync();

        // Act - move the first (oldest, lowest SortKey) clip to the top
        var result = await clipService.MoveClipSortOrderAsync(_testDatabaseKey, first.Id, true);
        await DbContext.SaveChangesAsync();

        // Assert
        await Assert.That(result).IsTrue();

        var movedClip = await clipService.GetByIdAsync(_testDatabaseKey, first.Id);
        await Assert.That(movedClip!.SortKey).IsGreaterThan(second.SortKey);
        await Assert.That(movedClip.SortKey).IsGreaterThan(third.SortKey);
    }

    [Test]
    public async Task MoveClipSortOrderAsync_ToBottom_ShouldBeBelowAllSiblingSortKeys()
    {
        // Arrange
        var clipService = CreateClipService();
        var collectionId = Guid.NewGuid();

        var first = await clipService.CreateAsync(_testDatabaseKey, new Clip
        {
            Type = ClipType.Text,
            TextContent = "First",
            ContentHash = "sort_hash_4",
            CollectionId = collectionId,
            CapturedAt = DateTime.UtcNow,
        });

        var second = await clipService.CreateAsync(_testDatabaseKey, new Clip
        {
            Type = ClipType.Text,
            TextContent = "Second",
            ContentHash = "sort_hash_5",
            CollectionId = collectionId,
            CapturedAt = DateTime.UtcNow,
        });

        await DbContext.SaveChangesAsync();

        // Act - move the most recently captured (highest SortKey) clip to the bottom
        var result = await clipService.MoveClipSortOrderAsync(_testDatabaseKey, second.Id, false);
        await DbContext.SaveChangesAsync();

        // Assert
        await Assert.That(result).IsTrue();

        var movedClip = await clipService.GetByIdAsync(_testDatabaseKey, second.Id);
        await Assert.That(movedClip!.SortKey).IsLessThan(first.SortKey);
    }

    [Test]
    public async Task MoveClipSortOrderAsync_WithNoSiblings_ShouldLeaveSortKeyUnchanged()
    {
        // Arrange
        var clipService = CreateClipService();
        var clip = await clipService.CreateAsync(_testDatabaseKey, new Clip
        {
            Type = ClipType.Text,
            TextContent = "Only clip",
            ContentHash = "sort_hash_6",
            CollectionId = Guid.NewGuid(),
            CapturedAt = DateTime.UtcNow,
        });

        await DbContext.SaveChangesAsync();
        var originalSortKey = clip.SortKey;

        // Act
        var result = await clipService.MoveClipSortOrderAsync(_testDatabaseKey, clip.Id, true);

        // Assert
        await Assert.That(result).IsTrue();

        var unchangedClip = await clipService.GetByIdAsync(_testDatabaseKey, clip.Id);
        await Assert.That(unchangedClip!.SortKey).IsEqualTo(originalSortKey);
    }

    /// <summary>
    /// Creates a clip service backed by a real ClipRepository over the shared test DbContext.
    /// </summary>
    private IClipService CreateClipService()
    {
        var contextFactory = A.Fake<IDatabaseContextFactory>();

        var logger = A.Fake<ILogger<ClipRepository>>();
        var repository = new ClipRepository(DbContext, logger);
        A.CallTo(() => contextFactory.GetClipRepository(_testDatabaseKey))
            .Returns(repository);

        var serviceLogger = A.Fake<ILogger<ClipService>>();

        return new ClipService(
            contextFactory,
            new ClipStore(contextFactory, NullLogger<ClipStore>.Instance),
            A.Fake<IConfigurationService>(),
            A.Fake<IEncryptionService>(),
            A.Fake<IDecryptedBlobCacheService>(),
            new RepositoryDatabases(contextFactory),
            A.Fake<IMessenger>(),
            serviceLogger);
    }
}
