using System.Text;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Models.Export;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Core.ValueObjects;
using ClipMate.Data;
using ClipMate.Data.Repositories;
using ClipMate.Data.Services;
using ClipMate.Platform;
using ClipMate.Platform.Interop;
using ClipMate.Platform.Services;
using ClipMate.Tests.Integration.Fakes;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TUnit.Core.Executors;

namespace ClipMate.Tests.Integration.Services;

/// <summary>
/// What an Encrypted Clip gives to a paste, an export and Append: its readable content while it is unlocked, and nothing
/// while it is locked. The Formats are built by the real clipboard code, but nothing is put on the clipboard.
/// </summary>
[TestExecutor<STAThreadExecutor>]
public class EncryptedClipContentTests : IntegrationTestBase
{
    private const string _databaseKey = "db_test0001";
    private const string _text = "The secret text";
    private const string _html = "<b>The secret HTML</b>";
    private const string _rtf = @"{\rtf1 The secret RTF}";
    private const string _title = "Secret title";

    private readonly List<IReadOnlyList<ClipboardFormatData>> _writes = [];
    private ClipAppendService _append = null!;
    private MemoryCache _cache = null!;
    private Clip _clip = null!;
    private ClipService _clips = null!;
    private ClipboardService _formats = null!;
    private EncryptionKey _key = null!;
    private DecryptedBlobCacheService _unlocked = null!;
    private CurrentClipWriter _writer = null!;

    [Before(Test)]
    public async Task SetupEncryptedClipAsync()
    {
        var connection = DbContext.Database.GetDbConnection();
        ClipMateDbContext CreateContext() => new(new DbContextOptionsBuilder<ClipMateDbContext>().UseSqlite(connection).Options);

        // A context for each repository, as the app has
        var factory = A.Fake<IDatabaseContextFactory>();
        A.CallTo(() => factory.GetClipRepository(_databaseKey)).ReturnsLazily(() => new ClipRepository(CreateContext(), NullLogger<ClipRepository>.Instance));
        A.CallTo(() => factory.GetClipDataRepository(_databaseKey)).ReturnsLazily(() => new ClipDataRepository(CreateContext()));
        A.CallTo(() => factory.GetBlobRepository(_databaseKey)).ReturnsLazily(() => new BlobRepository(CreateContext()));
        A.CallTo(() => factory.GetCollectionRepository(_databaseKey)).ReturnsLazily(() => new CollectionRepository(CreateContext()));

        var configuration = A.Fake<IConfigurationService>();
        A.CallTo(() => configuration.Configuration).Returns(new ClipMateConfiguration());

        _cache = new MemoryCache(new MemoryCacheOptions());
        _unlocked = new DecryptedBlobCacheService(_cache, NullLogger<DecryptedBlobCacheService>.Instance);
        var databases = new RepositoryDatabases(factory);
        _clips = new ClipService(factory, new ClipStore(factory, NullLogger<ClipStore>.Instance), configuration, new AesEncryptionService(), _unlocked,
            databases, A.Fake<IMessenger>(), NullLogger<ClipService>.Instance);

        // The real code builds the Formats; the port that would put them on the clipboard is a fake
        _formats = new ClipboardService(NullLogger<ClipboardService>.Instance, A.Fake<IWin32ClipboardInterop>(), configuration,
            A.Fake<IApplicationProfileService>(), A.Fake<ISoundService>(), _unlocked);
        var clipboard = A.Fake<IClipboardService>();
        A.CallTo(() => clipboard.SetClipboardContentAsync(A<Clip>._, A<bool>._, A<CancellationToken>._))
            .Invokes((Clip clip, bool filtered, CancellationToken _) => _writes.Add(_formats.GetClipboardFormats(clip, filtered)));
        A.CallTo(() => clipboard.GetClipboardFormats(A<Clip>._, A<bool>._))
            .ReturnsLazily((Clip clip, bool filtered) => _formats.GetClipboardFormats(clip, filtered));

        var templates = A.Fake<ITemplateService>();
        A.CallTo(() => templates.TryApplyTemplate(A<Clip>._)).Returns(null);
        _writer = new CurrentClipWriter(clipboard, databases, _unlocked, templates, configuration, A.Fake<ISoundService>(), A.Fake<IMessenger>(),
            NullLogger<CurrentClipWriter>.Instance);

        var collections = A.Fake<ICollectionService>();
        A.CallTo(() => collections.GetActiveDatabaseKey()).Returns(_databaseKey);
        _append = new ClipAppendService(factory, collections, _clips, A.Fake<ISoundService>(), NullLogger<ClipAppendService>.Instance);

        var collection = new Collection { Id = Guid.NewGuid(), Name = "Inbox", CreatedAt = DateTime.UtcNow };
        DbContext.Collections.Add(collection);
        await DbContext.SaveChangesAsync();

        var saved = await _clips.CreateAsync(_databaseKey, new Clip
        {
            Id = Guid.NewGuid(),
            Type = ClipType.Html,
            Title = _title,
            TextContent = _text,
            HtmlContent = _html,
            RtfContent = _rtf,
            CapturedAt = DateTimeOffset.Now,
            CollectionId = collection.Id,
        });

        _key = EncryptionKey.FromPassphrase("correct horse");
        await Assert.That(await _clips.EncryptClipsAsync(_databaseKey, [saved.Id], _key)).IsEqualTo(1);

        // The clip as the clip list has it: no content
        _clip = (await _clips.GetByIdAsync(_databaseKey, saved.Id))!;
    }

    [After(Test)]
    public void DisposeEncryptedClip()
    {
        _key.Dispose();
        _formats.Dispose();
        _unlocked.Dispose();
        _cache.Dispose();
    }

    [Test]
    public async Task Selecting_AnUnlockedClip_WritesItsReadableContent()
    {
        // Arrange
        await UnlockAsync();

        // Act
        var written = await _writer.MakeCurrentAsync(_databaseKey, _clip.Id);

        // Assert
        await Assert.That(written).IsNotNull();
        await AssertReadableAsync(_writes.Single());
    }

    [Test]
    public async Task Selecting_ALockedClip_WritesNothing()
    {
        // Act
        var written = await _writer.MakeCurrentAsync(_databaseKey, _clip.Id);

        // Assert
        await Assert.That(written).IsNull();
        await Assert.That(_writes).IsEmpty();
        await Assert.That(_writer.CurrentClip).IsNull();
    }

    [Test]
    public async Task Selecting_AClipLockedAgain_WritesNothing()
    {
        // Arrange
        await UnlockAsync();
        await _clips.LockClipsAsync(_databaseKey, [_clip.Id]);

        // Act
        var written = await _writer.MakeCurrentAsync(_databaseKey, _clip.Id);

        // Assert
        await Assert.That(written).IsNull();
        await Assert.That(_writes).IsEmpty();
    }

    [Test]
    public async Task PowerPasting_AnUnlockedClip_OffersItsReadableContent()
    {
        // Arrange
        await UnlockAsync();
        await _clips.LoadBlobDataAsync(_databaseKey, _clip);

        // Act
        var formats = _writer.Prepare(_clip);

        // Assert
        await AssertReadableAsync(formats);
    }

    [Test]
    public async Task PowerPasting_ALockedClip_OffersNothing()
    {
        // Arrange
        await _clips.LoadBlobDataAsync(_databaseKey, _clip);

        // Act
        var formats = _writer.Prepare(_clip);

        // Assert
        await Assert.That(formats).IsEmpty();
    }

    [Test]
    public async Task PowerPasting_AClipLockedAfterItWasLoaded_OffersAndLeavesNothing()
    {
        // Arrange
        await UnlockAsync();
        await _clips.LoadBlobDataAsync(_databaseKey, _clip);
        await _clips.LockClipsAsync(_databaseKey, [_clip.Id]);

        // Act
        var formats = _writer.Prepare(_clip);
        await _writer.PutOnClipboardAsync(_clip);

        // Assert
        await Assert.That(formats).IsEmpty();
        await Assert.That(_writes).IsEmpty();
    }

    [Test]
    public async Task ExportingToFiles_WritesAnUnlockedClip_AndLeavesOutALockedOne()
    {
        // Arrange
        var export = new ExportImportService(_clips, NullLogger<ExportImportService>.Instance);
        var folder = Path.Combine(Path.GetTempPath(), "ClipMateTests", Guid.NewGuid().ToString("N"));
        var messages = new List<ExportProgressMessage>();

        try
        {
            // Act
            await export.ExportClipsToFilesAsync(_databaseKey, [_clip], folder, FileNamingStrategy.Sequential, progressCallback: messages.Add);
            var lockedFiles = Directory.GetFiles(folder);
            await UnlockAsync();
            await export.ExportClipsToFilesAsync(_databaseKey, [_clip], folder, FileNamingStrategy.Sequential);

            // Assert
            await Assert.That(lockedFiles).IsEmpty();
            await Assert.That(messages.Any(p => !p.Successful)).IsTrue();
            await Assert.That(await File.ReadAllTextAsync(Directory.GetFiles(folder).Single())).IsEqualTo(_html);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    public async Task ExportingToXml_AnUnlockedClip_KeepsItEncrypted()
    {
        // Arrange
        await UnlockAsync();

        // Act
        var copy = await _clips.GetStoredCopyAsync(_databaseKey, _clip);

        // Assert: the ciphertext the same passphrase opens after an import, and the clip in the list is as it was
        await Assert.That(copy.Encrypted).IsTrue();
        await Assert.That(copy.IsDecrypted).IsFalse();
        await Assert.That(copy.TextContent).IsNotNull();
        await Assert.That(copy.TextContent).DoesNotContain(_text);
        await Assert.That(copy.HtmlContent).DoesNotContain("secret");
        await Assert.That(copy.Title).IsNotEqualTo(_title);
        await Assert.That(_clip.IsDecrypted).IsTrue();
        await Assert.That(_clip.Title).IsEqualTo(_title);
    }

    [Test]
    public async Task Appending_AnUnlockedClip_AddsItsReadableText()
    {
        // Arrange
        await UnlockAsync();
        var other = new Clip { Id = Guid.NewGuid(), TextContent = "Plain", CollectionId = _clip.CollectionId };

        // Act
        var appended = await _append.AppendClipsAsync([other, _clip], " + ", false);

        // Assert
        await Assert.That(appended.TextContent).IsEqualTo($"Plain + {_text}");
    }

    [Test]
    public async Task Appending_ALockedClip_LeavesItOut()
    {
        // Arrange
        var other = new Clip { Id = Guid.NewGuid(), TextContent = "Plain", CollectionId = _clip.CollectionId };

        // Act
        var appended = await _append.AppendClipsAsync([other, _clip], " + ", false);

        // Assert
        await Assert.That(appended.TextContent).IsEqualTo("Plain");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AppendingACapture_ToAnEncryptedClip_IsRefusedAndLeavesItIntact(bool unlocked)
    {
        // Arrange
        if (unlocked)
            await UnlockAsync();

        // Act
        var append = async () => await _append.AppendCapturedTextAsync(_databaseKey, _clip.Id, "New text", "\\n", false);

        // Assert
        await Assert.That(append).Throws<InvalidOperationException>();
        await AssertOpensWithItsPassphraseAsync(_clip.Id);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CopyingToAnotherCollection_KeepsTheClipEncrypted(bool unlocked)
    {
        // Arrange
        if (unlocked)
            await UnlockAsync();

        // Act
        var copy = await _clips.CopyClipAsync(_databaseKey, _clip.Id, _clip.CollectionId!.Value);

        // Assert
        await AssertOpensWithItsPassphraseAsync(copy.Id);
    }

    [Test]
    public async Task CopyingToAnotherDatabase_KeepsTheClipEncrypted()
    {
        // Act
        var copy = await _clips.CopyClipCrossDatabaseAsync(_databaseKey, _clip.Id, _databaseKey, _clip.CollectionId!.Value);

        // Assert
        await AssertOpensWithItsPassphraseAsync(copy.Id);
    }

    [Test]
    public async Task MovingToAnotherDatabase_KeepsTheClipEncrypted()
    {
        // Act
        var moved = await _clips.MoveClipCrossDatabaseAsync(_databaseKey, _clip.Id, _databaseKey, _clip.CollectionId!.Value);

        // Assert
        await AssertOpensWithItsPassphraseAsync(moved.Id);
    }

    private async Task AssertOpensWithItsPassphraseAsync(Guid clipId)
    {
        _unlocked.ClearClip(clipId);
        var stored = (await _clips.GetByIdAsync(_databaseKey, clipId))!;
        await Assert.That(stored.Encrypted).IsTrue();
        await Assert.That(stored.Title).IsNotEqualTo(_title);

        await _clips.DecryptClipAsync(_databaseKey, stored, _key);
        await _clips.LoadBlobDataAsync(_databaseKey, stored);

        await Assert.That(stored.Title).IsEqualTo(_title);
        await AssertReadableAsync(_writer.Prepare(stored));
    }

    private Task UnlockAsync() => _clips.DecryptClipAsync(_databaseKey, _clip, _key);

    private static async Task AssertReadableAsync(IReadOnlyList<ClipboardFormatData> formats)
    {
        var content = formats.Select(p => Encoding.UTF8.GetString(p.Data) + Encoding.Unicode.GetString(p.Data)).ToList();
        await Assert.That(content.Any(p => p.Contains(_text))).IsTrue();
        await Assert.That(content.Any(p => p.Contains(_html))).IsTrue();
        await Assert.That(content.Any(p => p.Contains(_rtf))).IsTrue();
    }
}
