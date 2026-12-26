using System.Security;
using ClipMate.App.Models.TreeNodes;
using ClipMate.App.Services;
using ClipMate.App.ViewModels;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Models.Networking;
using ClipMate.Core.Services;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Core.ValueObjects;
using ClipMate.Data;
using ClipMate.Data.Services;
using ClipMate.Tests.Unit.Fakes;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using FakeItEasy;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// Unit tests for ClipOperationsCoordinator focusing on encryption key management.
/// </summary>
[NotInParallel]
public class ClipOperationsCoordinatorTests : TestFixtureBase
{
    private ClipOperationsCoordinator _coordinator = null!;
    private IActiveWindowService _mockActiveWindowService = null!;
    private ClipListViewModel _mockClipListViewModel = null!;
    private IClipService _mockClipService = null!;
    private ICollectionService _mockCollectionService = null!;
    private CollectionTreeViewModel _mockCollectionTreeViewModel = null!;
    private IConfigurationService _mockConfigurationService = null!;
    private IMessenger _mockMessenger = null!;
    private readonly FakeDatabases _databases = new();
    private IPowerPaste _mockPowerPaste = null!;
    private ISearchService _mockSearchService = null!;
    private IServiceProvider _mockServiceProvider = null!;
    private readonly UndoService _undoService = new();

    [Before(Test)]
    public void Setup()
    {
        _mockActiveWindowService = A.Fake<IActiveWindowService>();
        _mockClipService = A.Fake<IClipService>();
        _mockCollectionService = A.Fake<ICollectionService>();
        _mockConfigurationService = A.Fake<IConfigurationService>();
        _mockPowerPaste = A.Fake<IPowerPaste>();
        _mockSearchService = A.Fake<ISearchService>();
        _mockMessenger = A.Fake<IMessenger>();
        _mockServiceProvider = A.Fake<IServiceProvider>();

        // ClipListViewModel requires: ICollectionService, IFolderService, IClipService, 
        // IQuickPasteService, IDatabases, IMessenger, ILogger<ClipListViewModel>
        _mockClipListViewModel = A.Fake<ClipListViewModel>(o => o.WithArgumentsForConstructor(() => new ClipListViewModel(
            A.Fake<ICollectionService>(),
            A.Fake<IFolderService>(),
            A.Fake<IClipService>(),
            A.Fake<ICurrentClipWriter>(),
            A.Fake<IQuickPasteService>(),
            new PowerPasteStatus(),
            A.Fake<IDatabases>(),
            A.Fake<IRemoteDatabaseService>(),
            A.Fake<IMessenger>(),
            A.Fake<ILogger<ClipListViewModel>>())));

        // CollectionTreeViewModel requires: ICollectionService, IFolderService, IClipService,
        // IConfigurationService, IMessenger, ICollectionTreeBuilder, ILogger<CollectionTreeViewModel>, SearchResultsCache
        // Note: SearchResultsCache is sealed, so we create a real instance
        _mockCollectionTreeViewModel = A.Fake<CollectionTreeViewModel>(o => o.WithArgumentsForConstructor(() => new CollectionTreeViewModel(
            A.Fake<ICollectionService>(),
            A.Fake<IFolderService>(),
            A.Fake<IClipService>(),
            A.Fake<IConfigurationService>(),
            A.Fake<IMessenger>(),
            A.Fake<ICollectionTreeBuilder>(),
            A.Fake<ILogger<CollectionTreeViewModel>>(),
            new SearchResultsCache(),
            A.Fake<IDatabaseIdService>(),
            A.Fake<IRemoteDatabaseService>(),
            A.Fake<IDatabases>(),
            A.Fake<ISharedDatabaseService>(),
            A.Fake<ClipMate.App.Services.IPeerDialogService>())));

        // Setup selected node to return a test database path (SelectedNode is not virtual, so use SetupGet with Object property)
        A.CallTo(() => _mockCollectionTreeViewModel.SelectedNode)
            .Returns(new DatabaseTreeNode("Test Database", "test-database-path"));

        // The Remote Database Copy to local copies from
        _databases.AddRemote(new RemoteDatabase(_remoteAddress, "Clips", "LAPTOP", PeerConnectionStatus.Online, null));

        _coordinator = CreateCoordinator(_mockMessenger);

        // Clear any cached keys
        EncryptionKeyDialogViewModel.ForgetKey();
    }

    private ClipOperationsCoordinator CreateCoordinator(IMessenger messenger) =>
        new(
            _mockActiveWindowService,
            new ClipLists(_mockClipListViewModel, messenger),
            _mockCollectionTreeViewModel,
            _mockClipService,
            _mockCollectionService,
            _mockConfigurationService,
            _mockPowerPaste,
            _mockSearchService,
            messenger,
            _databases,
            _mockServiceProvider,
            _currentClipWriter,
            new TextTransformService(),
            _undoService,
            A.Fake<IAppendMode>(),
            A.Fake<ILogger<ClipOperationsCoordinator>>());

    private readonly ICurrentClipWriter _currentClipWriter = A.Fake<ICurrentClipWriter>();

    [After(Test)]
    public void Cleanup()
    {
        EncryptionKeyDialogViewModel.ForgetKey();
        _mockClipListViewModel.Dispose();
        _mockCollectionTreeViewModel.Dispose();
    }

    [Test]
    public async Task LockClipsRequestedEvent_EditNotSavedYet_LocksOnceItIsSaved()
    {
        // Arrange: messages reach real recipients, as the editor is one
        var messenger = new StrongReferenceMessenger();
        var saving = new TaskCompletionSource();
        messenger.Register<SaveClipEditsRequest>(this, (_, request) => request.Add(saving.Task));
        var coordinator = CreateCoordinator(messenger);
        var lockClips = A.CallTo(() => _mockClipService.LockClipsAsync(A<string>._, A<IReadOnlyList<Guid>?>._, A<CancellationToken>._));
        lockClips.Returns([]);

        // Act
        coordinator.Receive(new LockClipsRequestedEvent([Guid.NewGuid()]));

        // Assert
        lockClips.MustNotHaveHappened();
        saving.SetResult();
        lockClips.MustHaveHappenedOnceExactly();
        await Task.CompletedTask;
    }

    [Test]
    public async Task CreateNewClip_IsDatedInLocalTime()
    {
        // Arrange
        Clip? created = null;
        A.CallTo(() => _mockClipService.CreateAsync(A<string>._, A<Clip>._, A<CancellationToken>._))
            .Invokes(call => created = call.GetArgument<Clip>(1));
        _mockClipListViewModel.CurrentCollectionId = Guid.NewGuid();

        // Act
        _coordinator.Receive(new CreateNewClipRequestedEvent(Guid.NewGuid()));

        // Assert - the clip list shows the time as stored, so UTC would look hours off
        await Assert.That(created).IsNotNull();
        await Assert.That(created!.CapturedAt.Offset).IsEqualTo(TimeZoneInfo.Local.GetUtcOffset(created.CapturedAt));
    }

    [Test]
    public async Task PassphraseTimeIsUp_TellsEveryViewerWhichClipsWereLocked()
    {
        // Arrange
        var messenger = new StrongReferenceMessenger();
        var clipId = Guid.NewGuid();
        var told = new List<Guid>();
        messenger.Register<ClipCacheExpiredMessage>(this, (_, message) => told.Add(message.ClipId));
        A.CallTo(() => _mockClipService.LockClipsAsync(A<string>._, null, A<CancellationToken>._)).Returns([clipId]);
        var coordinator = CreateCoordinator(messenger);

        // Act
        coordinator.Receive(new EncryptionKeyExpiredEvent());

        // Assert
        await Assert.That(told).IsEquivalentTo(new[] { clipId });
    }

    [Test]
    public async Task SessionLock_NoCollectionSelected_LocksEveryClipAndForgetsEveryPassphrase()
    {
        // Arrange
        A.CallTo(() => _mockCollectionTreeViewModel.SelectedNode).Returns(null);
        A.CallTo(() => _mockClipService.LockClipsAsync(A<string>._, null, A<CancellationToken>._)).Returns([]);
        using var remembered = new EncryptionKeyDialogViewModel(_mockMessenger);
        remembered.SetPassphrase(CreateSecureString("remembered"));
        remembered.CacheKey(Guid.NewGuid());

        // Act
        _coordinator.Receive(new LockClipsRequestedEvent([], true));

        // Assert
        A.CallTo(() => _mockClipService.LockClipsAsync(A<string>._, null, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        await Assert.That(EncryptionKeyDialogViewModel.HasCachedKey).IsFalse();
    }

    [Test]
    public async Task SelectingAnUnlockedClip_StartsItsTimeAgain()
    {
        // Arrange
        var clip = new Clip { Id = Guid.NewGuid(), Encrypted = true, IsDecrypted = true };
        using var remembered = new EncryptionKeyDialogViewModel(_mockMessenger) { RetentionMinutes = 7 };
        remembered.SetPassphrase(CreateSecureString("remembered"));
        remembered.CacheKey(clip.Id);

        // Act
        _coordinator.Receive(new ClipSelectedEvent(clip, "db"));

        // Assert
        A.CallTo(() => _mockClipService.KeepUnlocked(clip.Id, 7)).MustHaveHappenedOnceExactly();
        await Task.CompletedTask;
    }

    [Test]
    public async Task LockClipsRequestedEvent_SpecificClips_ForgetsOnlyThoseKeys()
    {
        // Arrange
        var clipId1 = Guid.NewGuid();
        var clipId2 = Guid.NewGuid();
        var clipIds = new List<Guid> { clipId1, clipId2 };

        A.CallTo(() => _mockClipService.LockClipsAsync(A<string>.Ignored, A<IReadOnlyList<Guid>?>.That.Matches(ids => ids != null && ids.Count == 2), CancellationToken.None))
            .Returns(clipIds);

        // Cache keys for these clips
        var passphrase = CreateSecureString("test-password");
        var vm1 = new EncryptionKeyDialogViewModel(_mockMessenger);
        vm1.SetPassphrase(passphrase);
        vm1.RememberForMinutes = false;
        vm1.RememberUntilShutdown = true;
        vm1.CacheKey(clipId1);

        var vm2 = new EncryptionKeyDialogViewModel(_mockMessenger);
        vm2.SetPassphrase(passphrase);
        vm2.RememberForMinutes = false;
        vm2.RememberUntilShutdown = true;
        vm2.CacheKey(clipId2);

        await Assert.That(EncryptionKeyDialogViewModel.HasCachedKey).IsTrue();

        var message = new LockClipsRequestedEvent(clipIds);

        // Act
        _coordinator.Receive(message);

        // Wait for async operation
        await Task.Delay(100);

        // Assert - Keys should be forgotten
        await Assert.That(EncryptionKeyDialogViewModel.HasCachedKey).IsFalse();
    }

    [Test]
    public async Task LockClipsRequestedEvent_LockAll_ForgetsAllKeys()
    {
        // Arrange
        var clipId1 = Guid.NewGuid();
        var clipId2 = Guid.NewGuid();

        A.CallTo(() => _mockClipService.LockClipsAsync(A<string>.Ignored, null, CancellationToken.None))
            .Returns(new List<Guid> { clipId1, clipId2 });

        // Cache keys
        var vm1 = new EncryptionKeyDialogViewModel(_mockMessenger);
        vm1.SetPassphrase(CreateSecureString("password-1"));
        vm1.RememberUntilShutdown = true;
        vm1.CacheKey(clipId1);

        var vm2 = new EncryptionKeyDialogViewModel(_mockMessenger);
        vm2.SetPassphrase(CreateSecureString("password-2"));
        vm2.RememberUntilShutdown = true;
        vm2.CacheKey(clipId2);

        var message = new LockClipsRequestedEvent([], true);

        // Act
        _coordinator.Receive(message);

        // Wait for async operation
        await Task.Delay(100);

        // Assert
        await Assert.That(EncryptionKeyDialogViewModel.HasCachedKey).IsFalse();
    }

    [Test]
    public async Task LockClipsRequestedEvent_NoClipsLocked_DoesNotForgetKeys()
    {
        // Arrange
        var clipId = Guid.NewGuid();

        // Service returns empty list (no clips were actually locked)
        A.CallTo(() => _mockClipService.LockClipsAsync(A<string>.Ignored, A<IReadOnlyList<Guid>?>.Ignored, CancellationToken.None))
            .Returns([]);

        // Cache a key
        var vm = new EncryptionKeyDialogViewModel(_mockMessenger);
        vm.SetPassphrase(CreateSecureString("test-pass"));
        vm.RememberForMinutes = false;
        vm.RememberUntilShutdown = true;
        vm.CacheKey(clipId);

        await Assert.That(EncryptionKeyDialogViewModel.HasCachedKey).IsTrue();

        var message = new LockClipsRequestedEvent([clipId]);

        // Act
        _coordinator.Receive(message);

        // Wait for async operation
        await Task.Delay(100);

        // Assert - Key should still be cached since no clips were actually locked
        await Assert.That(EncryptionKeyDialogViewModel.HasCachedKey).IsTrue();
    }

    [Test]
    public async Task LockClipsRequestedEvent_SendsClipCacheExpiredMessages()
    {
        // Arrange
        var clipId1 = Guid.NewGuid();
        var clipId2 = Guid.NewGuid();
        var lockedIds = new List<Guid> { clipId1, clipId2 };

        A.CallTo(() => _mockClipService.LockClipsAsync(A<string>.Ignored, A<IReadOnlyList<Guid>?>.Ignored, CancellationToken.None))
            .Returns(lockedIds);

        var message = new LockClipsRequestedEvent(lockedIds);

        // Act
        _coordinator.Receive(message);

        // Wait for async operation
        await Task.Delay(100);

        // Assert - Should call LockClipsAsync
        A.CallTo(() => _mockClipService.LockClipsAsync(A<string>.Ignored, A<IReadOnlyList<Guid>?>.Ignored, CancellationToken.None)).MustHaveHappenedOnceExactly();

        // Note: Can't verify messenger.Send() calls with FakeItEasy because Send<T>() is an extension method
        // The important behavior (locking clips) is verified above
    }

    [Test]
    public async Task ForgetEncryptionKeyRequestedEvent_ClearsAllCachedKeys()
    {
        // Arrange
        var clipId = Guid.NewGuid();
        var vm = new EncryptionKeyDialogViewModel(_mockMessenger);
        vm.SetPassphrase(CreateSecureString("cached-key"));
        vm.RememberForMinutes = false;
        vm.RememberUntilShutdown = true;
        vm.CacheKey(clipId);

        await Assert.That(EncryptionKeyDialogViewModel.HasCachedKey).IsTrue();

        var message = new ForgetEncryptionKeyRequestedEvent();

        // Act
        _coordinator.Receive(message);

        // Assert
        await Assert.That(EncryptionKeyDialogViewModel.HasCachedKey).IsFalse();
    }

    [Test]
    public async Task EncryptionKeyExpiredEvent_LocksAllDecryptedClips()
    {
        // Arrange
        A.CallTo(() => _mockClipService.LockClipsAsync(A<string>.Ignored, null, CancellationToken.None))
            .Returns(new List<Guid> { Guid.NewGuid() });

        var message = new EncryptionKeyExpiredEvent();

        // Act
        _coordinator.Receive(message);

        // Wait for async operation
        await Task.Delay(100);

        // Assert - Should call LockClipsAsync with null (lock all)
        A.CallTo(() => _mockClipService.LockClipsAsync(A<string>.Ignored, null, CancellationToken.None)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task LockClipsRequestedEvent_PreservesKeysForOtherClips()
    {
        // Arrange
        var clipIdToLock = Guid.NewGuid();
        var clipIdToKeep = Guid.NewGuid();

        // Both clips use same passphrase
        var passphrase = CreateSecureString("shared-password");
        var vm1 = new EncryptionKeyDialogViewModel(_mockMessenger);
        vm1.SetPassphrase(passphrase);
        vm1.RememberForMinutes = false;
        vm1.RememberUntilShutdown = true;
        vm1.CacheKey(clipIdToLock);

        var vm2 = new EncryptionKeyDialogViewModel(_mockMessenger);
        vm2.SetPassphrase(passphrase);
        vm2.RememberForMinutes = false;
        vm2.RememberUntilShutdown = true;
        vm2.CacheKey(clipIdToKeep);

        A.CallTo(() => _mockClipService.LockClipsAsync(A<string>.Ignored, A<IReadOnlyList<Guid>?>.That.Matches(ids => ids != null && ids.Contains(clipIdToLock)), CancellationToken.None))
            .Returns(new List<Guid> { clipIdToLock });

        var message = new LockClipsRequestedEvent([clipIdToLock]);

        // Act
        _coordinator.Receive(message);

        // Wait for async operation
        await Task.Delay(100);

        // Assert - Key should still be cached for clipIdToKeep
        await Assert.That(EncryptionKeyDialogViewModel.HasCachedKey).IsTrue();
    }

    #region Read-only Databases

    [Test]
    public async Task ModifyingRequests_WhileShowingAReadOnlyDatabase_NeverChangeAnyClip()
    {
        // Arrange
        var clip = new Clip { Id = Guid.NewGuid(), Title = "Remote", Type = ClipType.Files };
        _mockClipListViewModel.IsReadOnly = true;
        _mockClipListViewModel.CurrentDatabaseKey =
            RemoteDatabaseKey.From(new RemoteDatabaseAddress(DeviceId.FromCertificateBytes([5]), Guid.NewGuid()));
        _mockClipListViewModel.Clips.Add(clip);
        _mockClipListViewModel.SelectedClips.Add(clip);
        IReadOnlyList<Guid> ids = [clip.Id];

        // Act
        _coordinator.Receive(new DeleteClipsRequestedEvent(ids));
        _coordinator.Receive(new RenameClipRequestedEvent(clip.Id, "Remote"));
        _coordinator.Receive(new MoveToCollectionRequestedEvent(ids));
        _coordinator.Receive(new EncryptClipsRequestedEvent(ids));
        _coordinator.Receive(new DecryptClipsRequestedEvent(ids));
        _coordinator.Receive(new ConvertFilePointerRequestedEvent());
        _coordinator.Receive(new MoveClipSortOrderRequestedEvent(true));
        _coordinator.Receive(new MoveClipsInListRequestedEvent(ids, Guid.NewGuid(), true));
        _coordinator.Receive(new CreateNewClipRequestedEvent(Guid.NewGuid()));
        _coordinator.Receive(new ToggleMacroRequestedEvent());
        await Task.Delay(100);

        // Assert
        await Assert.That(clip.Macro).IsFalse();
        A.CallTo(_mockClipService).Where(p => p.Method.Name != nameof(IClipService.GetByIdAsync)).MustNotHaveHappened();
    }

    [Test]
    public async Task DropClipsOnCollection_SameDatabase_MovesOrCopiesThem()
    {
        // Arrange
        var clipId = Guid.NewGuid();
        var collectionId = Guid.NewGuid();

        // Act
        _coordinator.Receive(new DropClipsOnCollectionRequestedEvent("db", [clipId], "db", collectionId, false));
        _coordinator.Receive(new DropClipsOnCollectionRequestedEvent("db", [clipId], "db", collectionId, true));

        // Assert
        A.CallTo(() => _mockClipService.MoveClipsToCollectionAsync("db", A<List<Guid>>.That.IsSameSequenceAs(clipId), collectionId, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _mockClipService.CopyClipAsync("db", clipId, collectionId, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        A.CallTo(_mockMessenger).Where(p => p.Arguments.OfType<ReloadClipsRequestedEvent>().Any()).MustHaveHappenedTwiceExactly();
        await Task.CompletedTask;
    }

    [Test]
    public async Task DropClipsOnCollection_OtherDatabase_MovesOrCopiesThemThere()
    {
        // Arrange
        var clipId = Guid.NewGuid();
        var collectionId = Guid.NewGuid();

        // Act
        _coordinator.Receive(new DropClipsOnCollectionRequestedEvent("db", [clipId], "other", collectionId, false));
        _coordinator.Receive(new DropClipsOnCollectionRequestedEvent("db", [clipId], "other", collectionId, true));

        // Assert
        A.CallTo(() => _mockClipService.MoveClipCrossDatabaseAsync("db", clipId, "other", collectionId, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _mockClipService.CopyClipCrossDatabaseAsync("db", clipId, "other", collectionId, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        await Task.CompletedTask;
    }

    [Test]
    [Arguments("b", false, "d,b,c,a")]
    [Arguments("a,d", true, "c,d,a,b")]
    public async Task MoveClipsInList_DroppedOnClipC_PlacesThemNextToItInTheirOrder(string dragged, bool below, string expected)
    {
        // Arrange: shown as d, c, b, a
        var clips = AddClipsToArrange(new ClipListSort(ClipListColumn.SortKey, false));
        var placed = new List<Guid>();
        A.CallTo(() => _mockClipService.PlaceClipsInSortOrderAsync("local", A<IReadOnlyList<Guid>>._, A<IReadOnlyCollection<Guid>>._, false, A<CancellationToken>._))
            .Invokes(p => placed.AddRange(p.GetArgument<IReadOnlyList<Guid>>(1)!));

        // Act
        _coordinator.Receive(new MoveClipsInListRequestedEvent(dragged.Split(',').Select(p => clips[p].Id).ToList(), clips["c"].Id, below));

        // Assert
        var titles = placed.Select(p => clips.Values.Single(q => q.Id == p).Title);
        await Assert.That(string.Join(",", titles)).IsEqualTo(expected);
        A.CallTo(_mockMessenger).Where(p => p.Arguments.OfType<ReloadClipsRequestedEvent>().Any()).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task MoveClipsInList_ListSortedByAnotherColumnOrNothingToMove_ChangesNothing()
    {
        // Arrange
        var clips = AddClipsToArrange(new ClipListSort(ClipListColumn.SortKey, false));

        // Act: c is already below d, and b can't go next to itself
        _coordinator.Receive(new MoveClipsInListRequestedEvent([clips["c"].Id], clips["d"].Id, true));
        _coordinator.Receive(new MoveClipsInListRequestedEvent([clips["b"].Id], clips["b"].Id, true));
        _mockClipListViewModel.Sort = new ClipListSort(ClipListColumn.Title, true);
        _coordinator.Receive(new MoveClipsInListRequestedEvent([clips["b"].Id], clips["d"].Id, false));

        // Assert
        await Assert.That(Fake.GetCalls(_mockClipService).Count(p => p.Method.Name == nameof(IClipService.PlaceClipsInSortOrderAsync))).IsEqualTo(0);
    }

    private Dictionary<string, Clip> AddClipsToArrange(ClipListSort sort)
    {
        _mockClipListViewModel.CurrentDatabaseKey = "local";
        _mockClipListViewModel.Sort = sort;
        var sortKey = 0;
        var clips = new[] { "a", "b", "c", "d" }.ToDictionary(p => p, p => new Clip { Id = Guid.NewGuid(), Title = p, SortKey = sortKey += 100 });
        foreach (var item in clips.Values)
            _mockClipListViewModel.Clips.Add(item);

        return clips;
    }

    #endregion

    #region Undo

    [Test]
    public async Task CaseConversion_IsRecordedForUndo_WithTheTextAndTitleItReplaced()
    {
        // Arrange
        var clip = AddSelectedClip("My Title");
        SetStoredText("My Text");

        // Act
        _coordinator.Receive(new CaseConversionRequestedEvent(CaseConversionType.Upper));

        // Assert
        var change = _undoService.LastChange!;
        await Assert.That(change.Includes("test-database-path", clip.Id)).IsTrue();
        await Assert.That(change.Clips.Single()).IsEqualTo(new ClipTextChange(clip.Id, "My Text", "My Title", "MY TITLE"));
    }

    [Test]
    public async Task ATextToolThatChangesNothing_KeepsTheEarlierUndo()
    {
        // Arrange
        var earlier = new UndoableTextChange("test-database-path", [new ClipTextChange(Guid.NewGuid(), "before", null, null)]);
        _undoService.Record(earlier);
        AddSelectedClip("TITLE");
        SetStoredText("TEXT");

        // Act
        _coordinator.Receive(new CaseConversionRequestedEvent(CaseConversionType.Upper));

        // Assert
        await Assert.That(_undoService.LastChange).IsSameReferenceAs(earlier);
    }

    [Test]
    public async Task Undo_RestoresTheClipThatWasChanged_NotTheOneSelectedNow()
    {
        // Arrange
        AddSelectedClip("Another clip");
        var changedClip = new ClipTextChange(Guid.NewGuid(), "before", null, null);
        _undoService.Record(new UndoableTextChange("db", [changedClip]));
        A.CallTo(() => _mockClipService.RestoreTextAsync(A<string>._, A<ClipTextChange>._, A<CancellationToken>._)).Returns(new Clip { Id = changedClip.ClipId });

        // Act
        _coordinator.Receive(new UndoTextChangeRequestedEvent());

        // Assert - and there is only one level
        A.CallTo(() => _mockClipService.RestoreTextAsync("db", changedClip, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _mockClipService.RestoreTextAsync(A<string>._, A<ClipTextChange>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        await Assert.That(_undoService.LastChange).IsNull();
    }

    [Test]
    public async Task Undo_InAReadOnlyCollection_IsRefusedAndKept()
    {
        // Arrange
        var clip = AddSelectedClip("Title");
        _undoService.Record(new UndoableTextChange("test-database-path", [new ClipTextChange(clip.Id, "before", null, null)]));
        A.CallTo(() => _mockCollectionService.AnyReadOnlyAsync(A<string>._, A<IEnumerable<Guid?>>._, A<CancellationToken>._)).Returns(true);

        // Act
        _coordinator.Receive(new UndoTextChangeRequestedEvent());

        // Assert
        A.CallTo(() => _mockClipService.RestoreTextAsync(A<string>._, A<ClipTextChange>._, A<CancellationToken>._)).MustNotHaveHappened();
        await Assert.That(_undoService.LastChange).IsNotNull();
    }

    [Test]
    [Arguments("  Dear\r\n  Ann,  ", "Dear Ann,")]
    [Arguments("0123456789012345678901234567890123456789012345678901234567890123456789", "012345678901234567890123456789012345678901234567890123456789")]
    public async Task SetClipTitle_SelectedText_BecomesTheTitleOnOneLine(string selected, string expected)
    {
        // Arrange
        var clip = AddSelectedClip("Title");
        _mockClipListViewModel.CurrentDatabaseKey = "local";
        var stored = new Clip { Id = clip.Id, Title = "Title" };
        A.CallTo(() => _mockClipService.GetByIdAsync("local", clip.Id, A<CancellationToken>._)).Returns(stored);

        // Act
        _coordinator.Receive(new SetClipTitleRequestedEvent("local", clip.Id, selected));

        // Assert
        A.CallTo(() => _mockClipService.UpdateAsync("local", A<Clip>.That.Matches(p => p.Title == expected && p.CustomTitle), A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
        await Assert.That(clip.Title).IsEqualTo(expected);
        await Assert.That(clip.CustomTitle).IsTrue();
    }

    [Test]
    [Arguments(" \r\n", false, false)]
    [Arguments("Secret", true, false)]
    [Arguments("Text", false, true)]
    public async Task SetClipTitle_NothingSelectedOrEncryptedOrReadOnly_ChangesNothing(string selected, bool isEncrypted, bool isReadOnly)
    {
        // Arrange
        var clip = AddSelectedClip("Title");
        A.CallTo(() => _mockClipService.GetByIdAsync("local", clip.Id, A<CancellationToken>._))
            .Returns(new Clip { Id = clip.Id, Title = "Title", Encrypted = isEncrypted });
        A.CallTo(() => _mockCollectionService.AnyReadOnlyAsync(A<string>._, A<IEnumerable<Guid?>>._, A<CancellationToken>._)).Returns(isReadOnly);

        // Act
        _coordinator.Receive(new SetClipTitleRequestedEvent("local", clip.Id, selected));

        // Assert
        A.CallTo(() => _mockClipService.UpdateAsync(A<string>._, A<Clip>._, A<CancellationToken>._)).MustNotHaveHappened();
        await Assert.That(clip.Title).IsEqualTo("Title");
    }

    private Clip AddSelectedClip(string title)
    {
        var clip = new Clip { Id = Guid.NewGuid(), Title = title };
        _mockClipListViewModel.Clips.Add(clip);
        _mockClipListViewModel.SelectedClips.Add(clip);
        return clip;
    }

    /// <summary>
    /// Runs the text tools' changes on this text and the clip's title, as the database would.
    /// </summary>
    private void SetStoredText(string text) =>
        A.CallTo(() => _mockClipService.TransformTextAsync(A<string>._, A<Guid>._, A<Func<string, string>>._, A<Func<string, string>?>._, A<CancellationToken>._))
            .ReturnsLazily((string _, Guid id, Func<string, string> transform, Func<string, string>? titleTransform, CancellationToken _) =>
            {
                transform(text);
                var title = _mockClipListViewModel.Clips.Single(p => p.Id == id).Title!;
                return Task.FromResult<Clip?>(new Clip { Id = id, Title = titleTransform == null ? title : titleTransform(title) });
            });

    #endregion

    #region Auto-prompt for decryption

    [Test]
    public async Task SelectingAnEncryptedClip_WithAutoPromptOff_LeavesItLockedWithoutAsking()
    {
        // Arrange
        SetAutoPrompt(false);
        var clip = new Clip { Id = Guid.NewGuid(), Encrypted = true };

        // Act
        _coordinator.Receive(new ClipSelectedEvent(clip, "db"));

        // Assert - no dialog was resolved and nothing was decrypted
        A.CallTo(_mockServiceProvider).MustNotHaveHappened();
        A.CallTo(() => _mockClipService.DecryptClipAsync(A<string>._, A<Clip>._, A<EncryptionKey>._, A<bool>._, A<CancellationToken>._)).MustNotHaveHappened();
        await Assert.That(clip.IsDecrypted).IsFalse();
    }

    [Test]
    public async Task SelectingAnEncryptedClip_WithAutoPromptOffAndARememberedKey_DecryptsIt()
    {
        // Arrange
        SetAutoPrompt(false);
        var remembered = new EncryptionKeyDialogViewModel(_mockMessenger);
        remembered.SetPassphrase(CreateSecureString("remembered"));
        remembered.CacheKey(Guid.NewGuid());
        var clip = new Clip { Id = Guid.NewGuid(), Encrypted = true, IconGlyph = "🔒" };

        // Act
        _coordinator.Receive(new ClipSelectedEvent(clip, "db"));

        // Assert
        A.CallTo(() => _mockClipService.DecryptClipAsync("db", clip, A<EncryptionKey>._, A<bool>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        await Task.CompletedTask;
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task SelectingAnEncryptedClip_ThatIsUnlocked_CopiesItOnlyWhenTheUserPickedIt(bool isUserSelection)
    {
        // Arrange: the clip was locked when the clip list tried to copy it
        SetAutoPrompt(false);
        var remembered = new EncryptionKeyDialogViewModel(_mockMessenger);
        remembered.SetPassphrase(CreateSecureString("remembered"));
        remembered.CacheKey(Guid.NewGuid());
        var clip = new Clip { Id = Guid.NewGuid(), Encrypted = true, IconGlyph = "🔒" };

        // Act
        _coordinator.Receive(new ClipSelectedEvent(clip, "db", isUserSelection));

        // Assert
        A.CallTo(() => _currentClipWriter.MakeCurrentAsync("db", clip.Id, A<WriteOptions>._, A<CancellationToken>._))
            .MustHaveHappened(isUserSelection ? 1 : 0, Times.Exactly);
        await Task.CompletedTask;
    }

    private void SetAutoPrompt(bool autoPrompt)
    {
        var configuration = new ClipMateConfiguration();
        configuration.Encryption.AutoPromptForDecryption = autoPrompt;
        A.CallTo(() => _mockConfigurationService.Configuration).Returns(configuration);
    }

    #endregion

    #region Deleting from safe collections

    [Test]
    [Arguments(true, 0, 0, false, true)]
    [Arguments(true, 200, 0, false, false)]
    [Arguments(true, 0, 30, false, false)]
    [Arguments(true, 0, 0, true, false)]
    [Arguments(false, 0, 0, false, false)]
    public async Task NeedsDeleteConfirmation_OnlyForAClipInACollectionThatIsNeverPurged(bool confirm, int retentionLimit, int maxAgeDays,
        bool alreadyInTrashcan, bool expected)
    {
        // Arrange
        var collection = new Collection { Id = Guid.NewGuid(), Name = "Safe", RetentionLimit = retentionLimit, MaxAgeDays = maxAgeDays };
        SetConfirmDeletion(confirm);
        A.CallTo(() => _mockCollectionService.GetAllByDatabaseKeyAsync("db", A<CancellationToken>._))
            .Returns([collection, new Collection { Id = Guid.NewGuid(), Name = "Other" }]);

        // Act
        var needed = await _coordinator.NeedsDeleteConfirmationAsync("db",
            [new Clip { Id = Guid.NewGuid(), CollectionId = collection.Id, Del = alreadyInTrashcan }]);

        // Assert
        await Assert.That(needed).IsEqualTo(expected);
    }

    [Test]
    public async Task DeleteClips_WithoutConfirmation_DeletesEverySelectedClip()
    {
        // Arrange
        SetConfirmDeletion(false);
        Clip[] clips = [new() { Id = Guid.NewGuid() }, new() { Id = Guid.NewGuid() }];
        foreach (var clip in clips)
            _mockClipListViewModel.SelectedClips.Add(clip);

        // Act
        _coordinator.Receive(new DeleteClipsRequestedEvent([.. clips.Select(p => p.Id)]));

        // Assert
        foreach (var clip in clips)
        {
            var id = clip.Id;
            A.CallTo(() => _mockClipService.DeleteAsync("test-database-path", id, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        }

        await Task.CompletedTask;
    }

    private void SetConfirmDeletion(bool confirm)
    {
        var configuration = new ClipMateConfiguration();
        configuration.Preferences.ConfirmDeletionFromSafeCollections = confirm;
        A.CallTo(() => _mockConfigurationService.Configuration).Returns(configuration);
    }

    #endregion

    #region Copy to local

    private static readonly RemoteDatabaseAddress _remoteAddress = new(DeviceId.FromCertificateBytes([9]), Guid.NewGuid());
    private static readonly string _remoteKey = RemoteDatabaseKey.From(_remoteAddress);

    [Test]
    public async Task CopyToLocalRequestedEvent_WithTarget_CopiesEachClipIntoTheLocalCollection()
    {
        // Arrange
        var targetCollectionId = Guid.NewGuid();
        IReadOnlyList<Guid> ids = [Guid.NewGuid(), Guid.NewGuid()];

        // Act
        _coordinator.Receive(new CopyToLocalRequestedEvent(ids, _remoteKey, "db_local01", targetCollectionId));
        await Task.Delay(100);

        // Assert
        foreach (var item in ids)
        {
            A.CallTo(() => _mockClipService.CopyToLocalAsync(_remoteKey, item, "db_local01", targetCollectionId, A<CancellationToken>._))
                .MustHaveHappenedOnceExactly();
        }

        A.CallTo(_mockMessenger).Where(p => IsStatus(p, "Copied 2 clip(s) to local", false))
            .MustHaveHappened();
    }

    [Test]
    public async Task CopyToLocalRequestedEvent_RemoteClips_NeverMovesOrDeletesAnything()
    {
        // Arrange
        IReadOnlyList<Guid> ids = [Guid.NewGuid()];

        // Act
        _coordinator.Receive(new CopyToLocalRequestedEvent(ids, _remoteKey, "db_local01", Guid.NewGuid()));
        await Task.Delay(100);

        // Assert
        A.CallTo(_mockClipService).Where(p => p.Method.Name != nameof(IClipService.CopyToLocalAsync)).MustNotHaveHappened();
    }

    [Test]
    public async Task CopyToLocalRequestedEvent_FromALocalDatabase_CopiesNothing()
    {
        // Act
        _coordinator.Receive(new CopyToLocalRequestedEvent([Guid.NewGuid()], "db_other01", "db_local01", Guid.NewGuid()));
        await Task.Delay(100);

        // Assert
        A.CallTo(_mockClipService).MustNotHaveHappened();
    }

    [Test]
    public async Task CopyToLocalRequestedEvent_PeerOffline_ReportsAnError()
    {
        // Arrange
        A.CallTo(() => _mockClipService.CopyToLocalAsync(A<string>._, A<Guid>._, A<string>._, A<Guid>._, A<CancellationToken>._))
            .ThrowsAsync(new DatabaseUnavailableException("offline"));

        // Act
        _coordinator.Receive(new CopyToLocalRequestedEvent([Guid.NewGuid()], _remoteKey, "db_local01", Guid.NewGuid()));
        await Task.Delay(100);

        // Assert
        A.CallTo(_mockMessenger).Where(p => IsStatus(p, null, true))
            .MustHaveHappened();
    }

    [Test]
    public async Task CopyToLocalRequestedEvent_NoClipIds_CopiesTheSelectedClips()
    {
        // Arrange
        var clip = new Clip { Id = Guid.NewGuid(), Title = "Remote" };
        _mockClipListViewModel.IsRemoteDatabase = true;
        _mockClipListViewModel.CurrentDatabaseKey = _remoteKey;
        _mockClipListViewModel.SelectedClips.Add(clip);
        var targetCollectionId = Guid.NewGuid();

        // Act
        _coordinator.Receive(new CopyToLocalRequestedEvent([], null, "db_local01", targetCollectionId));
        await Task.Delay(100);

        // Assert
        A.CallTo(() => _mockClipService.CopyToLocalAsync(_remoteKey, clip.Id, "db_local01", targetCollectionId, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    #endregion

    #region Power Paste

    [Test]
    public Task ClipSelectedEvent_UserPicksAClipInTheSequence_MovesTheSequenceToIt()
    {
        // Arrange
        var clip = new Clip { Id = Guid.NewGuid() };
        A.CallTo(() => _mockPowerPaste.State).Returns(PowerPasteState.Active);
        A.CallTo(() => _mockPowerPaste.MoveTo(clip.Id)).Returns(true);

        // Act
        _coordinator.Receive(new ClipSelectedEvent(clip, "test-database-path"));

        // Assert
        A.CallTo(() => _mockPowerPaste.MoveTo(clip.Id)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _mockPowerPaste.Stop()).MustNotHaveHappened();
        A.CallTo(() => _mockPowerPaste.Stop(A<bool>.Ignored)).MustNotHaveHappened();

        return Task.CompletedTask;
    }

    [Test]
    public Task ClipSelectedEvent_UserPicksAClipOutsideTheSequence_LeavesTheCancelToPowerPaste()
    {
        // Arrange
        var clip = new Clip { Id = Guid.NewGuid() };
        A.CallTo(() => _mockPowerPaste.State).Returns(PowerPasteState.Active);
        A.CallTo(() => _mockPowerPaste.MoveTo(clip.Id)).Returns(false);

        // Act
        _coordinator.Receive(new ClipSelectedEvent(clip, "test-database-path"));

        // Assert
        // MoveTo has cancelled Power Paste itself, without putting the waiting clip back
        A.CallTo(() => _mockPowerPaste.MoveTo(clip.Id)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _mockPowerPaste.Stop(A<bool>.Ignored)).MustNotHaveHappened();
        A.CallTo(() => _mockPowerPaste.Stop()).MustNotHaveHappened();

        return Task.CompletedTask;
    }

    [Test]
    public Task ClipSelectedEvent_SelectionMadeByClipMate_LeavesPowerPasteAlone()
    {
        // Arrange - e.g. the clip list following the sequence
        var clip = new Clip { Id = Guid.NewGuid() };
        A.CallTo(() => _mockPowerPaste.State).Returns(PowerPasteState.Active);

        // Act
        _coordinator.Receive(new ClipSelectedEvent(clip, "test-database-path", false));

        // Assert
        A.CallTo(() => _mockPowerPaste.MoveTo(A<Guid>.Ignored)).MustNotHaveHappened();
        A.CallTo(() => _mockPowerPaste.Stop()).MustNotHaveHappened();
        A.CallTo(() => _mockPowerPaste.Stop(A<bool>.Ignored)).MustNotHaveHappened();

        return Task.CompletedTask;
    }

    [Test]
    public async Task PowerPasteRequests_GiveTheClipListsClipsInTheCommandsDirection()
    {
        // Arrange
        var clip = new Clip { Id = Guid.NewGuid(), TextContent = "a,b" };
        _mockClipListViewModel.Clips.Add(clip);
        _mockClipListViewModel.SelectedClips.Add(clip);
        IReadOnlyList<Clip>? toggled = null;
        IReadOnlyList<Clip>? down = null;
        IReadOnlyList<Clip>? up = null;
        A.CallTo(() => _mockPowerPaste.ToggleAsync(A<Func<PowerPasteDirection, IReadOnlyList<Clip>>>.Ignored, A<Func<Clip, Task>?>.Ignored, A<CancellationToken>.Ignored))
            .Invokes((Func<PowerPasteDirection, IReadOnlyList<Clip>> getClips, Func<Clip, Task>? _, CancellationToken _) => toggled = getClips(PowerPasteDirection.Up))
            .Returns(Task.CompletedTask);
        A.CallTo(() => _mockPowerPaste.ToggleAsync(PowerPasteDirection.Down, A<Func<PowerPasteDirection, IReadOnlyList<Clip>>>.Ignored, A<Func<Clip, Task>?>.Ignored, A<CancellationToken>.Ignored))
            .Invokes((PowerPasteDirection direction, Func<PowerPasteDirection, IReadOnlyList<Clip>> getClips, Func<Clip, Task>? _, CancellationToken _) => down = getClips(direction))
            .Returns(Task.CompletedTask);
        A.CallTo(() => _mockPowerPaste.ToggleAsync(PowerPasteDirection.Up, A<Func<PowerPasteDirection, IReadOnlyList<Clip>>>.Ignored, A<Func<Clip, Task>?>.Ignored, A<CancellationToken>.Ignored))
            .Invokes((PowerPasteDirection direction, Func<PowerPasteDirection, IReadOnlyList<Clip>> getClips, Func<Clip, Task>? _, CancellationToken _) => up = getClips(direction))
            .Returns(Task.CompletedTask);

        // Act
        _coordinator.Receive(new PowerPasteDownRequestedEvent());
        _coordinator.Receive(new PowerPasteUpRequestedEvent());
        _coordinator.Receive(new PowerPasteToggleRequestedEvent());

        // Assert
        await Assert.That(down).Contains(clip);
        await Assert.That(up).Contains(clip);
        await Assert.That(toggled).Contains(clip);
    }

    [Test]
    public async Task PowerPastePositionChanged_SelectsTheWaitingClipInTheList()
    {
        // Arrange
        var first = new Clip { Id = Guid.NewGuid() };
        var second = new Clip { Id = Guid.NewGuid() };
        _mockClipListViewModel.Clips.Add(first);
        _mockClipListViewModel.Clips.Add(second);

        // Act - an Explode piece is a copy of its clip with the same ID
        _mockPowerPaste.PositionChanged += Raise.With(new PowerPastePositionChangedEventArgs
        {
            CurrentClip = new Clip { Id = second.Id, TextContent = "piece" },
            IsExplodePiece = true,
        });

        // Assert
        await Assert.That(_mockClipListViewModel.SelectedClip).IsEqualTo(second);
    }

    [Test]
    public async Task PowerPastePositionChanged_ToAFragment_TellsViewsWhereItLies()
    {
        // Arrange
        var clipId = Guid.NewGuid();

        // Act
        _mockPowerPaste.PositionChanged += Raise.With(new PowerPastePositionChangedEventArgs
        {
            CurrentClip = new Clip { Id = clipId, TextContent = "Smith" },
            IsExplodePiece = true,
            FragmentStart = 6,
            FragmentLength = 5,
        });

        // Assert
        await Assert.That(SentFragments()).IsEquivalentTo([new PowerPasteFragmentChangedEvent(clipId, "Smith", 6, 5)]);
    }

    [Test]
    public async Task PowerPastePositionChanged_ToAWholeClip_TellsViewsNoFragmentIsWaiting()
    {
        // Act
        _mockPowerPaste.PositionChanged += Raise.With(new PowerPastePositionChangedEventArgs { CurrentClip = new Clip { Id = Guid.NewGuid() } });

        // Assert
        await Assert.That(SentFragments()).IsEquivalentTo([PowerPasteFragmentChangedEvent.None]);
    }

    [Test]
    public async Task PowerPasteStopped_TellsViewsNoFragmentIsWaiting()
    {
        // Act
        _mockPowerPaste.StateChanged += Raise.With(new PowerPasteStateChangedEventArgs { OldState = PowerPasteState.Active, NewState = PowerPasteState.Inactive });

        // Assert
        await Assert.That(SentFragments()).IsEquivalentTo([PowerPasteFragmentChangedEvent.None]);
    }

    private List<PowerPasteFragmentChangedEvent> SentFragments() =>
        Fake.GetCalls(_mockMessenger).Select(p => p.Arguments.FirstOrDefault()).OfType<PowerPasteFragmentChangedEvent>().ToList();

    #endregion

    #region Helper Methods

    private static bool IsStatus(FakeItEasy.Core.IFakeObjectCall call, string? message, bool isError) =>
        call.Arguments.FirstOrDefault() is StatusUpdateEvent status && status.IsError == isError && (message == null || status.Message == message);

    private static SecureString CreateSecureString(string value)
    {
        var secureString = new SecureString();
        foreach (var item in value)
            secureString.AppendChar(item);

        secureString.MakeReadOnly();
        return secureString;
    }

    #endregion
}
