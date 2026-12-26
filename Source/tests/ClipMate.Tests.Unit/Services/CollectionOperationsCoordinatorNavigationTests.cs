using ClipMate.App.Models.TreeNodes;
using ClipMate.App.Services;
using ClipMate.App.ViewModels;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Services;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data;
using ClipMate.Data.Services;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.Extensions.Logging;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// Resequence Sort Keys, and Switch to Favorite Collection (F6).
/// </summary>
[NotInParallel]
public class CollectionOperationsCoordinatorNavigationTests : TestFixtureBase
{
    private readonly IClipService _clipService = A.Fake<IClipService>();
    private readonly StrongReferenceMessenger _messenger = new();
    private ClipListViewModel _clipList = null!;
    private CollectionOperationsCoordinator _coordinator = null!;
    private CollectionTreeViewModel _tree = null!;

    [Before(Test)]
    public void Setup()
    {
        _clipList = new ClipListViewModel(A.Fake<ICollectionService>(), A.Fake<IFolderService>(), _clipService, A.Fake<ICurrentClipWriter>(),
            A.Fake<IQuickPasteService>(), new PowerPasteStatus(), A.Fake<IDatabases>(), A.Fake<IRemoteDatabaseService>(), A.Fake<IMessenger>(),
            A.Fake<ILogger<ClipListViewModel>>());

        _tree = new CollectionTreeViewModel(A.Fake<ICollectionService>(), A.Fake<IFolderService>(), _clipService, A.Fake<IConfigurationService>(),
            A.Fake<IMessenger>(), A.Fake<ICollectionTreeBuilder>(), A.Fake<ILogger<CollectionTreeViewModel>>(), new SearchResultsCache(),
            A.Fake<IDatabaseIdService>(), A.Fake<IRemoteDatabaseService>(), A.Fake<IDatabases>(), A.Fake<ISharedDatabaseService>(),
            A.Fake<IPeerDialogService>());

        _coordinator = new CollectionOperationsCoordinator(A.Fake<IActiveWindowService>(), A.Fake<IAppendMode>(), new ClipLists(_clipList, _messenger), _tree, _clipService,
            A.Fake<IClipAppendService>(), A.Fake<ICollectionService>(), A.Fake<IConfigurationService>(), A.Fake<ICurrentClipWriter>(),
            A.Fake<IDatabaseManager>(), _messenger, A.Fake<IServiceProvider>(), A.Fake<ILogger<CollectionOperationsCoordinator>>());
    }

    [After(Test)]
    public void Cleanup()
    {
        _messenger.UnregisterAll(_coordinator);
        _clipList.Dispose();
        _tree.Dispose();
    }

    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task Resequence_WithAtMostOneClipSelected_TakesTheWholeListAsShown(int selected)
    {
        // Arrange - the list is sorted by a column, so it shows the clips in another order
        var clips = AddClips(3);
        foreach (var clip in clips.Take(selected))
            _clipList.SelectedClips.Add(clip);

        ShowInOrder(clips[2], clips[0], clips[1]);

        // Act & Assert
        await Assert.That(_coordinator.GetClipsToResequence().SequenceEqual([clips[2], clips[0], clips[1]])).IsTrue();
    }

    [Test]
    public async Task Resequence_WithSeveralClipsSelected_TakesThoseInTheOrderShown()
    {
        // Arrange - selected from bottom to top
        var clips = AddClips(4);
        _clipList.SelectedClips.Add(clips[3]);
        _clipList.SelectedClips.Add(clips[1]);

        // Act & Assert
        await Assert.That(_coordinator.GetClipsToResequence().SequenceEqual([clips[1], clips[3]])).IsTrue();
    }

    [Test]
    public async Task Resequence_RenumbersTheClipsAndReloadsTheList()
    {
        // Arrange
        var clips = AddClips(2);
        var reloads = 0;
        _messenger.Register<ReloadClipsRequestedEvent>(this, (_, _) => reloads++);

        // Act
        await _coordinator.ResequenceAsync("db", clips, 1000, -10);

        // Assert
        A.CallTo(() => _clipService.ResequenceSortKeysAsync("db", A<IReadOnlyList<Guid>>.That.IsSameSequenceAs(clips.Select(p => p.Id)), 1000, -10, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
        await Assert.That(reloads).IsEqualTo(1);
    }

    [Test]
    public async Task SwitchToFavorite_GoesToTheNextFavoriteAndWrapsAround()
    {
        // Arrange
        var inbox = CreateNode("InBox", true);
        var safe = CreateNode("Safe", false);
        var work = CreateNode("Work", true);
        foreach (var node in new[] { inbox, safe, work })
            _tree.RootNodes.Add(node);

        _tree.SelectedNode = safe;

        // Act & Assert
        _coordinator.Receive(new SwitchToFavoriteCollectionRequestedEvent());
        await Assert.That(_tree.SelectedNode).IsSameReferenceAs(work);

        _coordinator.Receive(new SwitchToFavoriteCollectionRequestedEvent());
        await Assert.That(_tree.SelectedNode).IsSameReferenceAs(inbox);
    }

    [Test]
    public async Task SwitchToFavorite_WithoutFavorites_StaysPut()
    {
        // Arrange
        var safe = CreateNode("Safe", false);
        _tree.RootNodes.Add(safe);
        _tree.SelectedNode = safe;

        // Act
        _coordinator.Receive(new SwitchToFavoriteCollectionRequestedEvent());

        // Assert
        await Assert.That(_tree.SelectedNode).IsSameReferenceAs(safe);
    }

    private static CollectionTreeNode CreateNode(string name, bool favorite) => new(new Collection { Id = Guid.NewGuid(), Name = name, Favorite = favorite });

    private List<Clip> AddClips(int count)
    {
        var clips = Enumerable.Range(0, count).Select(_ => new Clip { Id = Guid.NewGuid() }).ToList();
        foreach (var clip in clips)
            _clipList.Clips.Add(clip);

        return clips;
    }

    private void ShowInOrder(params Clip[] clips) => _messenger.Register<DisplayedClipsQuery>(this, (_, query) => query.Answer(clips, true));
}
