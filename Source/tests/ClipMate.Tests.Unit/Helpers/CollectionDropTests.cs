using ClipMate.App.Helpers;
using ClipMate.App.Models.TreeNodes;
using ClipMate.Core.Models;
using DevExpress.Xpf.Core;

namespace ClipMate.Tests.Unit.Helpers;

public class CollectionDropTests
{
    private readonly DatabaseTreeNode _database = new("My Clips", "db");

    [Test]
    [Arguments(DropPosition.Before)]
    [Arguments(DropPosition.Inside)]
    [Arguments(DropPosition.After)]
    public async Task IsAllowed_AnotherCollectionOrTheDatabase_IsAllowed(DropPosition position)
    {
        // Arrange
        var inbox = Add(_database, new Collection { Title = "InBox" });
        var letters = Add(inbox, new Collection { Title = "Letters" });
        var safe = Add(_database, new Collection { Title = "Safe" });

        // Act and assert
        await Assert.That(CollectionDrop.IsAllowed([safe], letters, position)).IsTrue();
        await Assert.That(CollectionDrop.IsAllowed([letters], safe, position)).IsTrue();
        await Assert.That(CollectionDrop.IsAllowed([letters], _database, position)).IsTrue();
    }

    [Test]
    [Arguments(DropPosition.Before)]
    [Arguments(DropPosition.Inside)]
    [Arguments(DropPosition.After)]
    public async Task IsAllowed_InsideItself_IsRefused(DropPosition position)
    {
        // Arrange
        var inbox = Add(_database, new Collection { Title = "InBox" });
        var letters = Add(inbox, new Collection { Title = "Letters" });
        var deep = Add(letters, new Collection { Title = "Deep" });

        // Act and assert
        await Assert.That(CollectionDrop.IsAllowed([inbox], inbox, position)).IsFalse();
        await Assert.That(CollectionDrop.IsAllowed([inbox], letters, position)).IsFalse();
        await Assert.That(CollectionDrop.IsAllowed([inbox], deep, position)).IsFalse();
    }

    [Test]
    public async Task IsAllowed_ReadOnlyCollection_TakesNothingNewButKeepsItsOrderEditable()
    {
        // Arrange
        var kept = Add(_database, new Collection { Title = "Kept", ReadOnly = true });
        var first = Add(kept, new Collection { Title = "First" });
        var second = Add(kept, new Collection { Title = "Second" });
        var safe = Add(_database, new Collection { Title = "Safe" });

        // Act and assert
        await Assert.That(CollectionDrop.IsAllowed([safe], kept, DropPosition.Inside)).IsFalse();
        await Assert.That(CollectionDrop.IsAllowed([safe], first, DropPosition.After)).IsFalse();
        await Assert.That(CollectionDrop.IsAllowed([safe], kept, DropPosition.After)).IsTrue();
        await Assert.That(CollectionDrop.IsAllowed([second], first, DropPosition.Before)).IsTrue();
    }

    [Test]
    public async Task IsAllowed_VirtualCollectionOrAnotherDatabase_IsRefused()
    {
        // Arrange
        var safe = Add(_database, new Collection { Title = "Safe" });
        var container = new VirtualCollectionsContainerNode { Parent = _database };
        var today = Add(container, new Collection { Title = "Today", LmType = CollectionLmType.Virtual });
        var elsewhere = Add(new DatabaseTreeNode("Work", "work"), new Collection { Title = "InBox" });

        // Act and assert
        await Assert.That(CollectionDrop.IsAllowed([safe], container, DropPosition.Inside)).IsFalse();
        await Assert.That(CollectionDrop.IsAllowed([safe], today, DropPosition.Inside)).IsFalse();
        await Assert.That(CollectionDrop.IsAllowed([today], safe, DropPosition.Inside)).IsFalse();
        await Assert.That(CollectionDrop.IsAllowed([safe], elsewhere, DropPosition.Inside)).IsFalse();
    }

    [Test]
    public async Task IsAllowed_Folder_TakesCollectionsInsideOnly()
    {
        // Arrange
        var safe = Add(_database, new Collection { Title = "Safe" });
        var folder = new FolderTreeNode(new Folder { Id = Guid.NewGuid(), Name = "Projects" }) { Parent = _database };

        // Act and assert
        await Assert.That(CollectionDrop.IsAllowed([safe], folder, DropPosition.Inside)).IsTrue();
        await Assert.That(CollectionDrop.IsAllowed([safe], folder, DropPosition.After)).IsFalse();
    }

    private static CollectionTreeNode Add(TreeNodeBase parent, Collection collection)
    {
        collection.Id = Guid.NewGuid();
        var node = new CollectionTreeNode(collection) { Parent = parent };
        parent.Children.Add(node);
        return node;
    }
}
