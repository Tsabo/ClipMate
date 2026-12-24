using System.Windows;
using ClipMate.App.Controls;
using ClipMate.App.Models;
using ClipMate.App.Models.TreeNodes;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Networking;

namespace ClipMate.Tests.Unit.Controls;

/// <summary>
/// What the collection tree does with clips dragged over it.
/// </summary>
public class CollectionTreeClipDropTests
{
    private const DragDropEffects _everything = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;

    [Test]
    public async Task GetClipDropEffect_WritableCollection_MovesUnlessTheClipsCanOnlyBeCopied()
    {
        // Arrange
        var node = CreateNode(new Collection { Title = "Safe" });
        var remoteKey = RemoteDatabaseKey.From(new RemoteDatabaseAddress(DeviceId.FromCertificateBytes([5]), Guid.NewGuid()));

        // Act and assert
        await Assert.That(GetEffect(node, Clips("db", true, false))).IsEqualTo(DragDropEffects.Move);
        await Assert.That(GetEffect(node, Clips(remoteKey, false, false))).IsEqualTo(DragDropEffects.Copy);
        await Assert.That(GetEffect(node, Clips("db", false, true))).IsEqualTo(DragDropEffects.Copy);
        await Assert.That(GetEffect(node, Clips("db", false, false))).IsEqualTo(DragDropEffects.None);

        // Files are never offered to be moved, but the clip still is
        await Assert.That(CollectionTreeControl.GetClipDropEffect(Clips("db", true, false), node, DragDropEffects.Copy)).IsEqualTo(DragDropEffects.Copy);
    }

    [Test]
    public async Task GetClipDropEffect_ReadOnlyOrVirtualCollectionOrNoCollection_RefusesTheClips()
    {
        // Arrange
        var clips = Clips("db", true, true);

        // Act and assert
        await Assert.That(GetEffect(CreateNode(new Collection { ReadOnly = true }), clips)).IsEqualTo(DragDropEffects.None);
        await Assert.That(GetEffect(CreateNode(new Collection { LmType = CollectionLmType.Virtual }), clips)).IsEqualTo(DragDropEffects.None);
        await Assert.That(GetEffect(new DatabaseTreeNode("My Clips", "db"), clips)).IsEqualTo(DragDropEffects.None);
        await Assert.That(GetEffect(null, clips)).IsEqualTo(DragDropEffects.None);
    }

    private static DragDropEffects GetEffect(TreeNodeBase? node, ClipDragData clips) => CollectionTreeControl.GetClipDropEffect(clips, node, _everything);

    private static ClipDragData Clips(string databaseKey, bool canMove, bool asksForAction) => new(databaseKey, [Guid.NewGuid()], canMove, asksForAction);

    private static CollectionTreeNode CreateNode(Collection collection)
    {
        collection.Id = Guid.NewGuid();
        return new CollectionTreeNode(collection) { Parent = new DatabaseTreeNode("My Clips", "db") };
    }
}
