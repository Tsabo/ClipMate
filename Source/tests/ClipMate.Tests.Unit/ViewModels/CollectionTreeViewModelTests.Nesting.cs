using ClipMate.App.Models.TreeNodes;
using ClipMate.Core.Models;
using ClipMate.Core.ValueObjects;
using FakeItEasy;

namespace ClipMate.Tests.Unit.ViewModels;

public partial class CollectionTreeViewModelTests
{
    private readonly Guid _inboxId = Guid.NewGuid();
    private readonly Guid _safeId = Guid.NewGuid();

    [Test]
    public async Task NestCollectionsAsync_InACollection_MovesItAndKeepsTheSelectionAndWhatIsExpanded()
    {
        // Arrange
        ReturnTrees(BuildTree(false), BuildTree(true));
        A.CallTo(() => _mockCollectionService.NestCollectionsAsync(A<IReadOnlyCollection<Guid>>._, _inboxId, "default", A<CancellationToken>._)).Returns(1);
        await _viewModel.LoadAsync();
        var database = _viewModel.RootNodes[0];
        database.IsExpanded = true;
        _viewModel.SelectedNode = database.Children[1];

        // Act
        await _viewModel.NestCollectionsAsync([_safeId], database.Children[0]);

        // Assert
        var inbox = _viewModel.RootNodes[0].Children[0];
        await Assert.That(_viewModel.RootNodes[0].IsExpanded).IsTrue();
        await Assert.That(inbox.IsExpanded).IsTrue();
        await Assert.That(_viewModel.SelectedNode).IsSameReferenceAs(inbox.Children[0]);
    }

    [Test]
    public async Task NestCollectionsAsync_OnTheDatabase_TakesItOut()
    {
        // Arrange
        ReturnTrees(BuildTree(true), BuildTree(false));
        await _viewModel.LoadAsync();

        // Act
        await _viewModel.NestCollectionsAsync([_safeId], _viewModel.RootNodes[0]);

        // Assert
        A.CallTo(() => _mockCollectionService.NestCollectionsAsync(A<IReadOnlyCollection<Guid>>.That.Contains(_safeId), null, "default", A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [After(Test)]
    public void DisposeViewModel() => _viewModel.Dispose();

    private void ReturnTrees(params TreeNodeBase[] trees)
    {
        var remaining = new Queue<TreeNodeBase>(trees);
        A.CallTo(() => _mockCollectionTreeBuilder.BuildTreeAsync(A<TreeNodeType>._, A<CancellationToken>._)).ReturnsLazily(() => [remaining.Dequeue()]);
    }

    private DatabaseTreeNode BuildTree(bool safeIsInInbox)
    {
        var database = new DatabaseTreeNode("My Clips", "default");
        var inbox = new CollectionTreeNode(new Collection { Id = _inboxId, Title = "InBox" }) { Parent = database };
        database.Children.Add(inbox);
        TreeNodeBase parent = safeIsInInbox
            ? inbox
            : database;

        parent.Children.Add(new CollectionTreeNode(new Collection { Id = _safeId, Title = "Safe" }) { Parent = parent });
        return database;
    }
}
