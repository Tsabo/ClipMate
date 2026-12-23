using ClipMate.App.Models.TreeNodes;
using ClipMate.App.Services;
using ClipMate.Core.Models;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// Next collection and next favorite: the tree's order, inner collections and every Database included, wrapping around.
/// </summary>
public class CollectionTreeNavigatorTests
{
    private readonly DatabaseTreeNode _first = new("First", "first");
    private readonly CollectionTreeNode _inbox = Collection("InBox", favorite: true);
    private readonly CollectionTreeNode _inner = Collection("Inner", favorite: true);
    private readonly CollectionTreeNode _safe = Collection("Safe");
    private readonly DatabaseTreeNode _second = new("Second", "second");
    private readonly VirtualCollectionTreeNode _today = new(new Collection { Name = "Today", LmType = CollectionLmType.Virtual });
    private readonly CollectionTreeNode _work = Collection("Work");

    [Before(Test)]
    public void Setup()
    {
        _safe.Children.Add(_inner);
        _first.Children.Add(_inbox);
        _first.Children.Add(_safe);
        var container = new VirtualCollectionsContainerNode();
        container.Children.Add(_today);
        _first.Children.Add(container);
        _second.Children.Add(_work);
    }

    [Test]
    public async Task Next_StepsThroughEveryCollectionAndWrapsAround()
    {
        // Act
        List<TreeNodeBase?> steps = [_inbox];
        for (var i = 0; i < 5; i++)
            steps.Add(CollectionTreeNavigator.Next([_first, _second], steps[^1]));

        // Assert
        await Assert.That(steps).IsEquivalentTo(new List<TreeNodeBase?> { _inbox, _safe, _inner, _today, _work, _inbox });
    }

    [Test]
    public async Task Next_WithAFilter_SkipsTheOthersAndWrapsAround()
    {
        await Assert.That(Next(_inbox)).IsEqualTo(_inner);
        await Assert.That(Next(_inner)).IsEqualTo(_inbox);
        await Assert.That(Next(_work)).IsEqualTo(_inbox);
        await Assert.That(Next(null)).IsEqualTo(_inbox);
        return;

        TreeNodeBase? Next(TreeNodeBase? current) => CollectionTreeNavigator.Next([_first, _second], current, p => p.Favorite);
    }

    [Test]
    public async Task Next_WithoutAMatch_IsNull() =>
        await Assert.That(CollectionTreeNavigator.Next([_first, _second], _inbox, p => p.Name == "Missing")).IsNull();

    private static CollectionTreeNode Collection(string name, bool favorite = false) =>
        new(new Collection { Id = Guid.NewGuid(), Name = name, Favorite = favorite });
}
