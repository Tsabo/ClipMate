using ClipMate.App.Services;
using ClipMate.App.ViewModels;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data;
using ClipMate.Data.Services;
using ClipMate.Tests.Unit.Fakes;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.Extensions.Logging;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// With two clip lists, every command acts once, on the list in use, in that list's Database.
/// </summary>
[NotInParallel]
public class ClipListsTests : TestFixtureBase
{
    private const string MainKey = "db_main";
    private const string SecondKey = "db_second";
    private readonly IClipAppendService _append = A.Fake<IClipAppendService>();
    private readonly IClipService _clips = A.Fake<IClipService>();
    private readonly Clip _mainClip = NewClip("main");
    private readonly StrongReferenceMessenger _messenger = new();
    private readonly IPowerPaste _powerPaste = A.Fake<IPowerPaste>();
    private readonly IQuickPasteService _quickPaste = A.Fake<IQuickPasteService>();
    private readonly Clip _secondClip = NewClip("second");
    private readonly FakeDatabases _databases = new();
    private ClipOperationsCoordinator _clipOperations = null!;
    private CollectionOperationsCoordinator _collectionOperations = null!;
    private ClipLists _lists = null!;
    private CollectionTreeViewModel _tree = null!;

    [Before(Test)]
    public void Setup()
    {
        _databases.AddLocal(MainKey, "Main").WithClips(new ClipListScope.Trash(), _mainClip);
        _databases.AddLocal(SecondKey, "Second").WithClips(new ClipListScope.Trash(), _secondClip);
        _lists = new ClipLists(CreateList(MainKey, _mainClip), _messenger, CreateList(SecondKey, _secondClip));

        var configuration = A.Fake<IConfigurationService>();
        A.CallTo(() => configuration.Configuration).Returns(new ClipMateConfiguration());
        var collections = A.Fake<ICollectionService>();
        A.CallTo(() => collections.GetActiveDatabaseKey()).Returns(MainKey);

        _tree = new CollectionTreeViewModel(collections, A.Fake<IFolderService>(), _clips, configuration, A.Fake<IMessenger>(),
            A.Fake<ICollectionTreeBuilder>(), A.Fake<ILogger<CollectionTreeViewModel>>(), new SearchResultsCache(), A.Fake<IDatabaseIdService>(),
            A.Fake<IRemoteDatabaseService>(), A.Fake<IDatabases>(), A.Fake<ISharedDatabaseService>(), A.Fake<IPeerDialogService>());

        _clipOperations = new ClipOperationsCoordinator(A.Fake<IActiveWindowService>(), _lists, _tree, _clips, collections, configuration, _powerPaste,
            A.Fake<ISearchService>(), _messenger, new FakeDatabases(), A.Fake<IServiceProvider>(), A.Fake<ICurrentClipWriter>(), new TextTransformService(),
            new UndoService(), A.Fake<IAppendMode>(), A.Fake<ILogger<ClipOperationsCoordinator>>());

        _collectionOperations = new CollectionOperationsCoordinator(A.Fake<IActiveWindowService>(), A.Fake<IAppendMode>(), _lists, _tree, _clips, _append,
            collections, configuration, A.Fake<ICurrentClipWriter>(), A.Fake<IDatabaseManager>(), _messenger, A.Fake<IServiceProvider>(),
            A.Fake<ILogger<CollectionOperationsCoordinator>>());
    }

    [After(Test)]
    public void Cleanup()
    {
        _messenger.UnregisterAll(_clipOperations);
        _messenger.UnregisterAll(_collectionOperations);
        foreach (var item in _lists.All)
            item.Dispose();

        _tree.Dispose();
    }

    [Test]
    public async Task Use_OtherList_IsTheOnlyOneInUse()
    {
        // Arrange
        var changes = 0;
        _lists.CurrentChanged += (_, _) => changes++;

        // Act
        var changed = _lists.Use(_lists.Second!);
        var changedAgain = _lists.Use(_lists.Second!);

        // Assert
        await Assert.That(changed).IsTrue();
        await Assert.That(changedAgain).IsFalse();
        await Assert.That(changes).IsEqualTo(1);
        await Assert.That(_lists.Second!.IsInUse).IsTrue();
        await Assert.That(_lists.Main.IsInUse).IsFalse();
    }

    [Test]
    public async Task Use_OtherList_AnnouncesItsClipWithoutCopyingIt()
    {
        // Arrange
        _lists.Second!.SelectedClip = _secondClip;
        var announced = new List<ClipSelectedEvent>();
        _messenger.Register<ClipSelectedEvent>(this, (_, e) => announced.Add(e));

        // Act
        _lists.Use(_lists.Second);

        // Assert
        await Assert.That(announced.Count).IsEqualTo(1);
        await Assert.That(announced[0].SelectedClip).IsEqualTo(_secondClip);
        await Assert.That(announced[0].DatabaseKey).IsEqualTo(SecondKey);
        await Assert.That(announced[0].IsUserSelection).IsFalse();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Delete_ActsOnceOnTheListInUse(bool useSecond)
    {
        var (key, clip) = UseList(useSecond);

        _messenger.Send(new DeleteClipsRequestedEvent([]));

        await AssertOnlyCallAsync(nameof(IClipService.DeleteAsync), key, clip.Id);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Delete_InTheTrash_IsRefusedAndKeepsTheClip(bool useSecond)
    {
        // Arrange
        var (key, clip) = UseList(useSecond);
        await _lists.Current.LoadAsync(key, new ClipListScope.Trash());
        _lists.Current.SelectedClips.Clear();
        _lists.Current.SelectedClips.Add(clip);
        var refusals = new List<string>();
        _clipOperations.ShowRefusal = (text, _) => refusals.Add(text);

        // Act
        _messenger.Send(new DeleteClipsRequestedEvent([]));

        // Assert
        A.CallTo(() => _clips.DeleteAsync(A<string>._, A<Guid>._, A<CancellationToken>._)).MustNotHaveHappened();
        await Assert.That(refusals.Count).IsEqualTo(1);
        await Assert.That(refusals[0]).Contains("Empty Trash");
        await Assert.That(_lists.Current.Clips).Contains(clip);
    }

    [Test]
    public async Task Delete_WhenOnlyTheOtherListShowsTheTrash_DeletesTheClip()
    {
        // Arrange
        await _lists.Second!.LoadAsync(SecondKey, new ClipListScope.Trash());

        // Act
        _messenger.Send(new DeleteClipsRequestedEvent([]));

        // Assert
        await AssertOnlyCallAsync(nameof(IClipService.DeleteAsync), MainKey, _mainClip.Id);
    }

    [Test]
    public async Task TrashPurged_ListsShowingTheTrash_LoadItAgain()
    {
        // Arrange
        await _lists.Main.LoadAsync(MainKey, new ClipListScope.Trash());
        await _lists.Second!.LoadAsync(SecondKey, new ClipListScope.Trash());
        ((FakeDatabase)_databases.Get(MainKey)).WithClips(new ClipListScope.Trash());
        ((FakeDatabase)_databases.Get(SecondKey)).WithClips(new ClipListScope.Trash());

        // Act
        _messenger.Send(new TrashPurgedEvent());

        // Assert
        await Assert.That(_lists.Main.Clips).IsEmpty();
        await Assert.That(_lists.Second.Clips).IsEmpty();
        await Assert.That(_lists.Main.SelectedClip).IsNull();
    }

    [Test]
    public async Task TrashPurged_ListShowingACollection_IsLeftAlone()
    {
        // Act
        _messenger.Send(new TrashPurgedEvent());

        // Assert
        await Assert.That(_lists.Main.Clips).IsEquivalentTo([_mainClip]);
        await Assert.That(_lists.Main.SelectedClip).IsEqualTo(_mainClip);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Lock_ActsOnceOnTheListInUse(bool useSecond)
    {
        var (key, clip) = UseList(useSecond);

        _messenger.Send(new LockClipsRequestedEvent([]));

        await AssertOnlyCallAsync(nameof(IClipService.LockClipsAsync), key, clip.Id);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ChangeCase_ActsOnceOnTheListInUse(bool useSecond)
    {
        var (key, clip) = UseList(useSecond);

        _messenger.Send(new CaseConversionRequestedEvent(CaseConversionType.Upper));

        await AssertOnlyCallAsync(nameof(IClipService.TransformTextAsync), key, clip.Id);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ConvertFilePointer_ActsOnceOnTheListInUse(bool useSecond)
    {
        var (key, clip) = UseList(useSecond);
        clip.Type = ClipType.Files;

        _messenger.Send(new ConvertFilePointerRequestedEvent());

        await AssertOnlyCallAsync(nameof(IClipService.ConvertFilePointerToTextAsync), key, clip.Id);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MoveToTop_ActsOnceOnTheListInUse(bool useSecond)
    {
        var (key, clip) = UseList(useSecond);

        _messenger.Send(new MoveClipSortOrderRequestedEvent(true));

        await AssertOnlyCallAsync(nameof(IClipService.MoveClipSortOrderAsync), key, clip.Id);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Append_JoinsTheClipsOfTheListInUse(bool useSecond)
    {
        // Arrange
        var (key, clip) = UseList(useSecond);
        var other = NewClip("other");
        _lists.Current.Clips.Add(other);
        _lists.Current.SelectedClips.Add(other);

        // Act
        _messenger.Send(new AppendClipsRequestedEvent());

        // Assert
        var calls = Fake.GetCalls(_append).ToList();
        await Assert.That(calls.Count).IsEqualTo(1);
        await Assert.That(calls[0].Arguments.Get<IEnumerable<Clip>>(0)!.Select(p => p.Id)).IsEquivalentTo([clip.Id, other.Id]);
        await Assert.That(calls[0].Arguments.Get<string>(3)).IsEqualTo(key);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SelectAll_LeavesTheOtherListsSelectionAlone(bool useSecond)
    {
        // Arrange
        UseList(useSecond);
        foreach (var item in _lists.All)
            item.Clips.Add(NewClip("other"));

        // Act
        _messenger.Send(new SelectAllClipsRequestedEvent());

        // Assert
        await Assert.That(_lists.Current.SelectedClips.Count).IsEqualTo(2);
        await Assert.That(_lists.All.Single(p => p != _lists.Current).SelectedClips.Count).IsEqualTo(1);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task QuickPaste_PastesOnceFromTheListInUse(bool useSecond)
    {
        var (key, clip) = UseList(useSecond);

        _messenger.Send(new QuickPasteNowEvent());

        var pastes = Fake.GetCalls(_quickPaste).Where(p => p.Method.Name == nameof(IQuickPasteService.PasteClipAsync)).ToList();
        await Assert.That(pastes.Count).IsEqualTo(1);
        await Assert.That(pastes[0].Arguments.Get<string>(0)).IsEqualTo(key);
        await Assert.That(pastes[0].Arguments.Get<Clip>(1)).IsEqualTo(clip);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PowerPaste_RunsOverTheListInUse(bool useSecond)
    {
        var (_, clip) = UseList(useSecond);

        _messenger.Send(new PowerPasteToggleRequestedEvent());

        var toggles = Fake.GetCalls(_powerPaste).Where(p => p.Method.Name == nameof(IPowerPaste.ToggleAsync)).ToList();
        await Assert.That(toggles.Count).IsEqualTo(1);
        var getClips = toggles[0].Arguments.Get<Func<PowerPasteDirection, IReadOnlyList<Clip>>>(0)!;
        await Assert.That(getClips(PowerPasteDirection.Down)).IsEquivalentTo([clip]);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NextClip_MovesOnlyInTheListInUse(bool useSecond)
    {
        // Arrange
        UseList(useSecond);
        foreach (var item in _lists.All)
            item.Clips.Add(NewClip("next"));

        var other = _lists.All.Single(p => p != _lists.Current);
        var otherClip = other.SelectedClip;

        // Act
        _messenger.Send(new SelectNextClipEvent());

        // Assert
        await Assert.That(_lists.Current.SelectedClip!.Title).IsEqualTo("next");
        await Assert.That(other.SelectedClip).IsEqualTo(otherClip);
    }

    [Test]
    public async Task Find_ClipInBothLists_IsEachListsCopy()
    {
        // Arrange: each list loads its own copy of the clip
        var copy = new Clip { Id = _mainClip.Id, Title = "main" };
        _lists.Second!.CurrentDatabaseKey = MainKey;
        _lists.Second.Clips.Add(copy);

        // Act
        var found = _lists.Find(MainKey, _mainClip.Id);

        // Assert
        await Assert.That(found).IsEquivalentTo([_mainClip, copy]);
    }

    private static Clip NewClip(string title) => new() { Id = Guid.NewGuid(), Title = title, Type = ClipType.Text, TextContent = title };

    private ClipListViewModel CreateList(string databaseKey, Clip clip)
    {
        var list = new ClipListViewModel(A.Fake<ICollectionService>(), A.Fake<IFolderService>(), _clips, A.Fake<ICurrentClipWriter>(), _quickPaste,
            new PowerPasteStatus(), _databases, A.Fake<IRemoteDatabaseService>(), _messenger, A.Fake<ILogger<ClipListViewModel>>())
        {
            CurrentDatabaseKey = databaseKey,
        };

        list.Clips.Add(clip);
        list.SelectedClips.Add(clip);
        list.SelectedClip = clip;
        return list;
    }

    private (string Key, Clip Clip) UseList(bool second)
    {
        if (!second)
            return (MainKey, _mainClip);

        _lists.Use(_lists.Second!);
        return (SecondKey, _secondClip);
    }

    /// <summary>
    /// The clip service was called once with this method, for this clip in this Database.
    /// </summary>
    private async Task AssertOnlyCallAsync(string method, string databaseKey, Guid clipId)
    {
        var calls = Fake.GetCalls(_clips).Where(p => p.Method.Name == method).ToList();
        await Assert.That(calls.Count).IsEqualTo(1);
        await Assert.That(calls[0].Arguments.Get<string>(0)).IsEqualTo(databaseKey);
        var clipIds = calls[0].Arguments[1] is Guid id
            ? [id]
            : (IEnumerable<Guid>)calls[0].Arguments[1]!;

        await Assert.That(clipIds).IsEquivalentTo([clipId]);
    }
}
