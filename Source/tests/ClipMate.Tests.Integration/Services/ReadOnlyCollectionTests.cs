using ClipMate.Core.Constants;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Core.ValueObjects;
using ClipMate.Data;
using ClipMate.Data.Repositories;
using ClipMate.Data.Services;
using ClipMate.Platform;
using ClipMate.Platform.Services;
using ClipMate.Tests.Integration.Fakes;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClipMate.Tests.Integration.Services;

/// <summary>
/// The clips of a collection with Read Only set can't be edited, but can be moved and deleted, as in ClipMate 7.
/// </summary>
public class ReadOnlyCollectionTests : IntegrationTestBase
{
    private const string _databaseKey = "db_test0001";

    private Guid _clipId;
    private ClipService _clips = null!;
    private CollectionService _collections = null!;
    private IDatabaseContextFactory _factory = null!;
    private Collection _notes = null!;
    private Collection _reference = null!;

    [Before(Test)]
    public async Task SetupReadOnlyCollectionAsync()
    {
        _factory = A.Fake<IDatabaseContextFactory>();
        A.CallTo(() => _factory.GetClipRepository(_databaseKey)).Returns(new ClipRepository(DbContext, NullLogger<ClipRepository>.Instance));
        A.CallTo(() => _factory.GetClipDataRepository(_databaseKey)).Returns(new ClipDataRepository(DbContext));
        A.CallTo(() => _factory.GetBlobRepository(_databaseKey)).Returns(new BlobRepository(DbContext));
        A.CallTo(() => _factory.GetCollectionRepository(_databaseKey)).Returns(new CollectionRepository(DbContext));

        _collections = new CollectionService(A.Fake<IDatabaseManager>(), _factory, A.Fake<IConfigurationService>());
        _clips = new ClipService(_factory, new ClipStore(_factory, NullLogger<ClipStore>.Instance), A.Fake<IConfigurationService>(),
            new AesEncryptionService(), A.Fake<IDecryptedBlobCacheService>(), new RepositoryDatabases(_factory), A.Fake<IMessenger>(),
            NullLogger<ClipService>.Instance);

        _reference = new Collection { Id = Guid.NewGuid(), Title = "Reference", CreatedAt = DateTime.UtcNow, AcceptNewClips = true };
        _notes = new Collection { Id = Guid.NewGuid(), Title = "Notes", CreatedAt = DateTime.UtcNow, AcceptNewClips = true };
        DbContext.Collections.AddRange(_reference, _notes);
        await DbContext.SaveChangesAsync();
        _clipId = (await CreateClipAsync(_reference.Id)).Id;

        _reference.ReadOnly = true;
        await DbContext.SaveChangesAsync();
    }

    [Test]
    public async Task Edits_AreRefusedAndChangeNothing()
    {
        // Arrange
        var clip = (await _clips.GetByIdAsync(_databaseKey, _clipId))!;
        var activeCollections = A.Fake<ICollectionService>();
        A.CallTo(() => activeCollections.GetActiveDatabaseKey()).Returns(_databaseKey);
        var append = new ClipAppendService(_factory, activeCollections, _clips, A.Fake<ISoundService>(), NullLogger<ClipAppendService>.Instance);
        using var key = EncryptionKey.FromPassphrase("Read-Only-Passphrase!");

        // Act & Assert
        await AssertRefusedAsync(() => _clips.TransformTextAsync(_databaseKey, _clipId, p => p.ToUpperInvariant(), null));
        await AssertRefusedAsync(() => _clips.RestoreTextAsync(_databaseKey, new ClipTextChange(_clipId, "before", null, null)));
        await AssertRefusedAsync(() => _clips.ConvertFilePointerToTextAsync(_databaseKey, _clipId));
        await AssertRefusedAsync(() => _clips.EncryptClipsAsync(_databaseKey, [_clipId], key));
        await AssertRefusedAsync(() => append.AppendClipsAsync([clip, clip], "\\n", false));
        await AssertRefusedAsync(() => append.AppendCapturedTextAsync(_databaseKey, _clipId, "more", "\\n", false));

        await Assert.That(await DbContext.Clips.AsNoTracking().CountAsync()).IsEqualTo(1);
        await Assert.That((await DbContext.BlobTxt.AsNoTracking().SingleAsync()).Data).IsEqualTo("Some text");
        await Assert.That((await DbContext.Clips.AsNoTracking().SingleAsync()).Encrypted).IsFalse();
    }

    [Test]
    public async Task EncryptingClipsOfSeveralCollections_RefusesAllWhenOneIsReadOnly()
    {
        // Arrange
        var other = await CreateClipAsync(_notes.Id);
        using var key = EncryptionKey.FromPassphrase("Read-Only-Passphrase!");

        // Act & Assert
        await AssertRefusedAsync(() => _clips.EncryptClipsAsync(_databaseKey, [other.Id, _clipId], key));
        await Assert.That(await DbContext.Clips.AsNoTracking().AnyAsync(p => p.Encrypted)).IsFalse();
    }

    [Test]
    public async Task MovingAndDeleting_StillWork()
    {
        // Act: moved out, where it can be edited
        await _clips.MoveClipAsync(_databaseKey, _clipId, _notes.Id);
        var changed = await _clips.TransformTextAsync(_databaseKey, _clipId, p => p.ToUpperInvariant(), null);

        // Assert
        await Assert.That(changed).IsNotNull();

        _notes.ReadOnly = true;
        await DbContext.SaveChangesAsync();
        await _clips.SoftDeleteClipsAsync(_databaseKey, [_clipId]);
        await Assert.That((await DbContext.Clips.AsNoTracking().SingleAsync()).Del).IsTrue();
    }

    [Test]
    public async Task AnyReadOnly_CollectionThatOnlyTakesNoNewClips_IsNotReadOnly()
    {
        // Arrange: Safe, for example, takes no new clips but its clips can be edited
        _notes.AcceptNewClips = false;
        await DbContext.SaveChangesAsync();

        // Act & Assert
        await Assert.That(await _collections.AnyReadOnlyAsync(_databaseKey, [_notes.Id, null])).IsFalse();
        await Assert.That(await _collections.AnyReadOnlyAsync(_databaseKey, [_notes.Id, _reference.Id])).IsTrue();
    }

    private static async Task AssertRefusedAsync(Func<Task> edit) =>
        await Assert.That(edit).Throws<InvalidOperationException>().WithMessage(CollectionMessages.ReadOnly);

    private Task<Clip> CreateClipAsync(Guid collectionId) =>
        _clips.CreateAsync(_databaseKey, new Clip
        {
            Type = ClipType.Text,
            Title = "Some clip",
            TextContent = "Some text",
            ContentHash = Guid.NewGuid().ToString("N"),
            CapturedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            CollectionId = collectionId,
        });
}
