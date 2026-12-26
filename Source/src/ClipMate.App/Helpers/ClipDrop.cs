using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ClipMate.App.Models;
using ClipMate.App.Models.TreeNodes;
using ClipMate.Core.Events;
using ClipMate.Core.Models.Networking;
using CommunityToolkit.Mvvm.Messaging;
using ContextMenu = System.Windows.Controls.ContextMenu;
using DragDropEffects = System.Windows.DragDropEffects;
using MenuItem = System.Windows.Controls.MenuItem;

namespace ClipMate.App.Helpers;

/// <summary>
/// Dropping clips on a collection, in the collection tree or on a clip list that shows it.
/// </summary>
public static class ClipDrop
{
    /// <summary>
    /// What dropping <paramref name="clips" /> on <paramref name="node" /> does: moves them, or copies them when they
    /// can't be moved from a Remote Database or were dragged with the right button, which asks.
    /// </summary>
    public static DragDropEffects GetEffect(ClipDragData clips, TreeNodeBase? node, DragDropEffects allowedEffects)
    {
        ArgumentNullException.ThrowIfNull(clips);
        if (GetTarget(node) == null || !(clips.CanMove || clips.AsksForAction || IsRemote(clips)))
            return DragDropEffects.None;

        return clips.CanMove && allowedEffects.HasFlag(DragDropEffects.Move)
            ? DragDropEffects.Move
            : DragDropEffects.Copy;
    }

    /// <summary>
    /// Moves or copies <paramref name="clips" /> to the collection of <paramref name="node" />, after asking which if they
    /// were dragged with the right button.
    /// </summary>
    /// <param name="clips">The clips.</param>
    /// <param name="node">The collection's node.</param>
    /// <param name="messenger">Takes the request.</param>
    /// <param name="target">Where they were dropped.</param>
    public static void Drop(ClipDragData clips, TreeNodeBase? node, IMessenger messenger, FrameworkElement target)
    {
        ArgumentNullException.ThrowIfNull(clips);
        ArgumentNullException.ThrowIfNull(messenger);
        ArgumentNullException.ThrowIfNull(target);
        if (GetTarget(node) is not var (databaseKey, collectionId) || clips.ClipIds.Count == 0)
            return;

        if (!clips.AsksForAction)
        {
            Send(messenger, clips, databaseKey, collectionId, !clips.CanMove);
            return;
        }

        var copy = new MenuItem { Header = "_Copy Here" };
        copy.Click += (_, _) => Send(messenger, clips, databaseKey, collectionId, true);
        var move = new MenuItem { Header = "_Move Here", IsEnabled = clips.CanMove };
        move.Click += (_, _) => Send(messenger, clips, databaseKey, collectionId, false);
        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.MousePoint };
        menu.Items.Add(copy);
        menu.Items.Add(move);
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Cancel" });

        // Once the drag is over: until then, it has the mouse
        _ = target.Dispatcher.BeginInvoke(() => menu.IsOpen = true, DispatcherPriority.Input);
    }

    private static bool IsRemote(ClipDragData clips) => RemoteDatabaseKey.IsRemote(clips.DatabaseKey);

    private static void Send(IMessenger messenger, ClipDragData clips, string databaseKey, Guid collectionId, bool isCopy)
    {
        // Copying a Remote Database's clips is Copy to local
        if (IsRemote(clips))
            messenger.Send(new CopyToLocalRequestedEvent(clips.ClipIds, clips.DatabaseKey, databaseKey, collectionId));
        else
            messenger.Send(new DropClipsOnCollectionRequestedEvent(clips.DatabaseKey, clips.ClipIds, databaseKey, collectionId, isCopy));
    }

    /// <summary>
    /// The local Database and collection that clips dropped on <paramref name="node" /> go to: a local, writable,
    /// non-virtual collection. <c>null</c> for anything else, including every node of a Remote Database.
    /// </summary>
    private static (string DatabaseKey, Guid CollectionId)? GetTarget(TreeNodeBase? node)
    {
        if (node is not CollectionTreeNode { Collection: { ReadOnly: false, IsVirtual: false } collection })
            return null;

        for (var current = node.Parent; current != null; current = current.Parent)
        {
            if (current is DatabaseTreeNode databaseNode)
            {
                // Only local Databases have DatabaseTreeNodes; a Remote Database's node is a RemoteDatabaseTreeNode
                return string.IsNullOrEmpty(databaseNode.DatabasePath)
                    ? null
                    : (databaseNode.DatabasePath, collection.Id);
            }
        }

        return null;
    }
}
