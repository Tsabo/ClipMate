using ClipMate.App.Models.TreeNodes;
using DevExpress.Xpf.Core;

namespace ClipMate.App.Helpers;

/// <summary>
/// Where collections dragged in the collection tree can go.
/// </summary>
public static class CollectionDrop
{
    /// <summary>
    /// Whether <paramref name="collections" /> can be dropped at <paramref name="position" /> of <paramref name="target" />:
    /// beside another collection, inside a collection or folder, or on their Database, which takes them out of whatever they
    /// are in.
    /// </summary>
    public static bool IsAllowed(IReadOnlyCollection<CollectionTreeNode> collections, TreeNodeBase? target, DropPosition position)
    {
        ArgumentNullException.ThrowIfNull(collections);
        if (target == null || collections.Count == 0 || collections.Any(p => p.Collection.IsVirtual || GetDatabase(p) is not { } database || database != GetDatabase(target)))
            return false;

        // Never inside themselves, at any depth
        if (collections.Any(p => IsInOrSame(target, p)))
            return false;

        return target switch
        {
            DatabaseTreeNode => true,
            FolderTreeNode => position == DropPosition.Inside && AcceptsAll(target, collections),
            CollectionTreeNode { Collection.IsVirtual: true } => false,
            CollectionTreeNode => AcceptsAll(position == DropPosition.Inside
                ? target
                : target.Parent, collections),
            var _ => false,
        };
    }

    /// <summary>
    /// A collection with Read Only set takes nothing new. What is in it already can still be put in another order.
    /// </summary>
    private static bool AcceptsAll(TreeNodeBase? parent, IEnumerable<CollectionTreeNode> collections) =>
        parent is not CollectionTreeNode { Collection.ReadOnly: true } || collections.All(p => p.Parent == parent);

    private static DatabaseTreeNode? GetDatabase(TreeNodeBase node)
    {
        var current = node;
        while (current is not null and not DatabaseTreeNode)
            current = current.Parent;

        return current as DatabaseTreeNode;
    }

    private static bool IsInOrSame(TreeNodeBase node, TreeNodeBase ancestor)
    {
        for (var current = node; current != null; current = current.Parent)
        {
            if (current == ancestor)
                return true;
        }

        return false;
    }
}
