using ClipMate.App.Models.TreeNodes;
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

namespace ClipMate.Tests.Unit.ViewModels;

/// <summary>
/// Classic's second clip list stays on its collection and never changes the active one.
/// </summary>
[NotInParallel]
public class TackedClipListViewModelTests : TestFixtureBase
{
    private const string Key = "db_main";
    private const string OtherKey = "db_other";
    private readonly Collection _inbox = new() { Id = Guid.NewGuid(), Title = "Inbox" };
    private readonly Collection _safe = new() { Id = Guid.NewGuid(), Title = "Safe" };
    private readonly Clip _inboxClip = NewClip("inbox");
    private readonly Clip _safeClip = NewClip("safe");
    private readonly Clip _otherSafeClip = NewClip("other safe");
    private readonly StrongReferenceMessenger _messenger = new();
    private readonly ICollectionService _collections = A.Fake<ICollectionService>();
    private readonly IQuickPasteService _quickPaste = A.Fake<IQuickPasteService>();
    private readonly ClipMateConfiguration _settings = new() { DefaultDatabase = Key };
    private readonly List<string> _statuses = [];
    private FakeDatabase _database = null!;
    private FakeDatabases _databases = null!;
    private TackedClipListViewModel _list = null!;
    private ClipListViewModel _main = null!;
    private ClipLists _lists = null!;
    private CollectionTreeViewModel _tree = null!;

    [Before(Test)]
    public void Setup()
    {
        _databases = new FakeDatabases();
        _database = _databases.AddLocal(Key, "My Clips");
        _database.WithClips(new ClipListScope.Collection(_inbox.Id), _inboxClip);
        _database.WithClips(new ClipListScope.Collection(_safe.Id), _safeClip, _otherSafeClip);
        _databases.AddLocal(OtherKey, "Other");

        var configuration = A.Fake<IConfigurationService>();
        A.CallTo(() => configuration.Configuration).Returns(_settings);
        _tree = new CollectionTreeViewModel(_collections, A.Fake<IFolderService>(), A.Fake<IClipService>(), configuration, _messenger,
            A.Fake<ICollectionTreeBuilder>(), A.Fake<ILogger<CollectionTreeViewModel>>(), new SearchResultsCache(), A.Fake<IDatabaseIdService>(),
            A.Fake<IRemoteDatabaseService>(), _databases, A.Fake<ISharedDatabaseService>(), A.Fake<IPeerDialogService>());

        ShowTree(new CollectionTreeNode(_inbox), new CollectionTreeNode(_safe));

        _main = new ClipListViewModel(_collections, A.Fake<IFolderService>(), A.Fake<IClipService>(), A.Fake<ICurrentClipWriter>(), _quickPaste,
            new PowerPasteStatus(), _databases, A.Fake<IRemoteDatabaseService>(), _messenger, A.Fake<ILogger<ClipListViewModel>>());

        _list = new TackedClipListViewModel(_collections, A.Fake<IFolderService>(), A.Fake<IClipService>(), A.Fake<ICurrentClipWriter>(), _quickPaste,
            new PowerPasteStatus(), _databases, A.Fake<IRemoteDatabaseService>(), _messenger, _tree, configuration, A.Fake<ILogger<ClipListViewModel>>());

        _lists = new ClipLists(_main, _messenger, _list);
        _messenger.Register<StatusUpdateEvent>(this, (_, e) => _statuses.Add(e.Message));
        Fake.ClearRecordedCalls(_collections);
    }

    [After(Test)]
    public void Cleanup()
    {
        _messenger.UnregisterAll(this);
        _messenger.UnregisterAll(_lists);
        _list.Dispose();
        _main.Dispose();
        _tree.Dispose();
    }

    [Test]
    public async Task Open_FirstTime_ShowsTheDefaultDatabasesFirstCollection()
    {
        await _list.OpenAsync();

        await Assert.That(_list.Title).IsEqualTo("Inbox");
        await Assert.That(_list.Clips.Select(p => p.Id)).IsEquivalentTo([_inboxClip.Id]);
        await Assert.That(_settings.Preferences.ClassicSecondListCollection).IsEqualTo(_inbox.Id.ToString());
    }

    [Test]
    public async Task Open_FirstTime_ShowsAnotherCollectionThanTheActiveOne()
    {
        // Arrange
        _tree.SelectedNode = Node(_inbox);

        // Act
        await _list.OpenAsync();

        // Assert
        await Assert.That(_list.Title).IsEqualTo("Safe");
    }

    [Test]
    public async Task Tack_ShowsAndRemembersTheCollection_WithoutMakingItActive()
    {
        // Arrange
        await _list.OpenAsync();
        var activeChanges = 0;
        _messenger.Register<CollectionNodeSelectedEvent>(this, (_, _) => activeChanges++);

        // Act
        await _list.TackAsync(Node(_safe));

        // Assert
        await Assert.That(_list.Title).IsEqualTo("Safe");
        await Assert.That(_list.Clips.Count).IsEqualTo(2);
        await Assert.That(_settings.Preferences.ClassicSecondListDatabase).IsEqualTo(Key);
        await Assert.That(_settings.Preferences.ClassicSecondListCollection).IsEqualTo(_safe.Id.ToString());
        await Assert.That(activeChanges).IsEqualTo(0);
        await Assert.That(Fake.GetCalls(_collections).Any(p => p.Method.Name.StartsWith("SetActive", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Tack_ToTheTrash_ShowsAndRemembersIt()
    {
        // Arrange
        var deleted = NewClip("deleted");
        _database.WithClips(new ClipListScope.Trash(), deleted);
        var trash = new TrashcanVirtualCollectionNode(Key);
        ShowTree(new CollectionTreeNode(_inbox), new CollectionTreeNode(_safe), trash);
        await _list.OpenAsync();

        // Act
        await _list.TackAsync(trash);
        _list.Close();
        await _list.OpenAsync();

        // Assert
        await Assert.That(_list.Title).IsEqualTo("Trashcan");
        await Assert.That(_list.Clips.Select(p => p.Id)).IsEquivalentTo([deleted.Id]);
        await Assert.That(_list.ShowsTrash).IsTrue();
    }

    [Test]
    public async Task ActiveCollectionChanges_StaysOnItsOwn()
    {
        // Arrange
        await OpenOnSafeAsync();
        _lists.Use(_list);

        // Act
        _messenger.Send(new CollectionNodeSelectedEvent(_inbox.Id, null, Key));

        // Assert
        await Assert.That(_list.CurrentCollectionId).IsEqualTo(_safe.Id);
        await Assert.That(_list.Clips.Count).IsEqualTo(2);
        await Assert.That(_lists.Current).IsEqualTo(_main);
    }

    [Test]
    public async Task CollectionRenamed_ShowsTheNewName()
    {
        await OpenOnSafeAsync();
        var requests = _database.PageRequests.Count;

        ShowTree(new CollectionTreeNode(_inbox), new CollectionTreeNode(new Collection { Id = _safe.Id, Title = "Vault" }));
        _messenger.Send(new CollectionTreeLoadedEvent());

        await Assert.That(_list.Title).IsEqualTo("Vault");
        await Assert.That(_database.PageRequests.Count).IsEqualTo(requests);
    }

    [Test]
    public async Task CollectionMovedIntoAnother_StaysOnIt()
    {
        await OpenOnSafeAsync();

        var parent = new CollectionTreeNode(_inbox);
        parent.Children.Add(new CollectionTreeNode(_safe) { Parent = parent });
        ShowTree(parent);
        _messenger.Send(new CollectionTreeLoadedEvent());

        await Assert.That(_list.CurrentCollectionId).IsEqualTo(_safe.Id);
        await Assert.That(_list.Clips.Count).IsEqualTo(2);
    }

    [Test]
    public async Task CollectionDeleted_ShowsAnotherOneAndSaysSo()
    {
        await OpenOnSafeAsync();

        ShowTree(new CollectionTreeNode(_inbox));
        _messenger.Send(new CollectionTreeLoadedEvent());

        await Assert.That(_list.Title).IsEqualTo("Inbox");
        await Assert.That(_list.Clips.Select(p => p.Id)).IsEquivalentTo([_inboxClip.Id]);
        await Assert.That(_statuses.Any(p => p.Contains("Safe no longer exists"))).IsTrue();
    }

    [Test]
    public async Task DatabaseClosedAndOpenedAgain_WaitsForItsCollection()
    {
        // Arrange
        await OpenOnSafeAsync();
        var nodes = _tree.RootNodes.ToList();

        // Act: another Database is still open
        _tree.RootNodes.Clear();
        _tree.RootNodes.Add(new DatabaseTreeNode("Other", OtherKey));
        _messenger.Send(new CollectionTreeLoadedEvent());

        // Assert
        await Assert.That(_list.Clips).IsEmpty();
        await Assert.That(_list.SelectedClip).IsNull();
        await Assert.That(_list.RemoteStatusMessage).IsNotNull();
        await Assert.That(_settings.Preferences.ClassicSecondListCollection).IsEqualTo(_safe.Id.ToString());

        // Act
        _tree.RootNodes.Clear();
        foreach (var item in nodes)
            _tree.RootNodes.Add(item);

        _messenger.Send(new CollectionTreeLoadedEvent());

        // Assert
        await Assert.That(_list.Clips.Count).IsEqualTo(2);
        await Assert.That(_list.RemoteStatusMessage).IsNull();
    }

    [Test]
    public async Task ReadOnlyDatabase_TakesNoNewClips()
    {
        _database.IsReadOnly = true;

        await OpenOnSafeAsync();

        await Assert.That(_list.IsReadOnly).IsTrue();
        await Assert.That(_list.Clips.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Closed_HoldsNothingAndIgnoresTheTree()
    {
        await OpenOnSafeAsync();

        _list.Close();
        _messenger.Send(new CollectionTreeLoadedEvent());

        await Assert.That(_list.Clips).IsEmpty();
        await Assert.That(_list.SelectedClips).IsEmpty();
        await Assert.That(_list.CurrentDatabaseKey).IsNull();
        await Assert.That(_settings.Preferences.ClassicSecondListCollection).IsEqualTo(_safe.Id.ToString());
    }

    [Test]
    public async Task Capture_IntoItsCollection_IsListedButNotSelected()
    {
        // Arrange
        await OpenOnSafeAsync();
        Select(_safeClip);
        var captured = NewClip("captured");
        captured.CollectionId = _safe.Id;

        // Act
        _messenger.Send(new ClipAddedEvent(captured, false, Key, _safe.Id, null));

        // Assert
        await Assert.That(_list.Clips.Contains(captured)).IsTrue();
        await Assert.That(_list.SelectedClip?.Id).IsEqualTo(_safeClip.Id);
    }

    [Test]
    public async Task Capture_IntoAnotherDatabaseWithTheSameCollectionId_IsNotListed()
    {
        await OpenOnSafeAsync();
        var captured = NewClip("captured");
        captured.CollectionId = _safe.Id;

        _messenger.Send(new ClipAddedEvent(captured, false, OtherKey, _safe.Id, null));

        await Assert.That(_list.Clips.Contains(captured)).IsFalse();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Capture_MakesTheMainListTheOneInUse_UnlessTheUserIsInTheSecond(bool isInSecond)
    {
        await OpenOnSafeAsync();
        _lists.Use(_list);
        _list.HasKeyboardFocus = isInSecond;

        _messenger.Send(new ClipAddedEvent(NewClip("captured"), false, Key, _inbox.Id, null) { Captured = true });

        await Assert.That(_lists.Current).IsEqualTo(isInSecond ? _list : _main);
    }

    [Test]
    public async Task ClipsDeleted_InAnotherDatabase_AreKept()
    {
        await OpenOnSafeAsync();

        _messenger.Send(new ClipsDeletedEvent([_safeClip.Id], OtherKey));

        await Assert.That(_list.Clips.Count).IsEqualTo(2);
    }

    [Test]
    public async Task ClipDeletedInTheOtherList_IsRemovedAndNotAnnounced()
    {
        // Arrange
        await OpenOnSafeAsync();
        Select(_safeClip);
        var announced = 0;
        _messenger.Register<ClipSelectedEvent>(this, (_, _) => announced++);

        // Act
        _messenger.Send(new ClipsDeletedEvent([_safeClip.Id], Key));
        await Task.Delay(300);

        // Assert
        await Assert.That(_list.Clips.Select(p => p.Id)).IsEquivalentTo([_otherSafeClip.Id]);
        await Assert.That(_list.SelectedClips.Any(p => p.Id == _safeClip.Id)).IsFalse();
        await Assert.That(announced).IsEqualTo(0);
    }

    [Test]
    public async Task Reload_KeepsTheOtherListsSelection()
    {
        // Arrange
        await OpenOnSafeAsync();
        Select(_otherSafeClip);
        _list.SelectedClips.Clear();
        _list.SelectedClips.Add(_otherSafeClip);
        _list.SelectedClips.Add(_safeClip);

        // Act
        await _lists.RefreshOthersAsync(_main);

        // Assert
        await Assert.That(_list.SelectedClip?.Id).IsEqualTo(_otherSafeClip.Id);
        await Assert.That(_list.SelectedClips.Select(p => p.Id)).IsEquivalentTo([_otherSafeClip.Id, _safeClip.Id]);
    }

    [Test]
    public async Task Use_LockedClip_IsAnnouncedAsStayingLocked()
    {
        await OpenOnSafeAsync();
        _safeClip.Encrypted = true;
        Select(_safeClip);
        ClipSelectedEvent? announced = null;
        _messenger.Register<ClipSelectedEvent>(this, (_, e) => announced = e);

        _lists.Use(_list);

        await Assert.That(announced?.KeepsLocked).IsTrue();
        await Assert.That(announced?.IsUserSelection).IsFalse();
    }

    [Test]
    public async Task ShowsAll_OnlyForItsOwnClipsAndDatabase()
    {
        await OpenOnSafeAsync();

        await Assert.That(_list.ShowsAll(Key, [_safeClip.Id])).IsTrue();
        await Assert.That(_list.ShowsAll(Key, [_safeClip.Id, _inboxClip.Id])).IsFalse();
        await Assert.That(_list.ShowsAll(OtherKey, [_safeClip.Id])).IsFalse();
    }

    private async Task OpenOnSafeAsync()
    {
        _settings.Preferences.ClassicSecondListDatabase = Key;
        _settings.Preferences.ClassicSecondListCollection = _safe.Id.ToString();
        await _list.OpenAsync();
    }

    private void Select(Clip clip)
    {
        _list.SelectClipWithoutCopying(clip.Id);
        _list.SelectedClips.Clear();
        _list.SelectedClips.Add(clip);
    }

    private TreeNodeBase Node(Collection collection) => CollectionTreeNavigator.Flatten(_tree.RootNodes)
        .First(p => CollectionTreeNavigator.GetCollection(p)?.Id == collection.Id);

    private void ShowTree(params TreeNodeBase[] nodes)
    {
        var database = new DatabaseTreeNode("My Clips", Key);
        foreach (var item in nodes)
        {
            item.Parent = database;
            database.Children.Add(item);
        }

        _tree.RootNodes.Clear();
        _tree.RootNodes.Add(database);
    }

    private static Clip NewClip(string title) => new() { Id = Guid.NewGuid(), Title = title, TextContent = title, Type = ClipType.Text };
}
