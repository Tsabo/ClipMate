using ClipMate.App.Models.TreeNodes;
using ClipMate.Core.Models;

namespace ClipMate.App.Services;

/// <summary>
/// Steps through the collections in the order the collection tree shows them, across all its local Databases.
/// </summary>
public static class CollectionTreeNavigator
{
    /// <summary>
    /// The collection a node stands for, or <c>null</c> for any other node.
    /// </summary>
    public static Collection? GetCollection(TreeNodeBase? node) => node switch
    {
        CollectionTreeNode collection => collection.Collection,
        VirtualCollectionTreeNode collection => collection.VirtualCollection,
        var _ => null,
    };

    /// <summary>
    /// The nodes under <paramref name="nodes" /> from top to bottom, whether or not they are expanded.
    /// </summary>
    public static IEnumerable<TreeNodeBase> Flatten(IEnumerable<TreeNodeBase> nodes) =>
        nodes.SelectMany(p => Flatten(p.Children).Prepend(p));

    /// <summary>
    /// The first collection below <paramref name="current" /> that matches, going on from the top after the last one. It is
    /// <paramref name="current" /> itself when no other matches, and <c>null</c> when none does.
    /// </summary>
    public static TreeNodeBase? Next(IEnumerable<TreeNodeBase> roots, TreeNodeBase? current, Func<Collection, bool>? matches = null)
    {
        var nodes = Flatten(roots).ToList();
        var start = current == null
            ? -1
            : nodes.IndexOf(current);

        return nodes.Skip(start + 1)
            .Concat(nodes.Take(start + 1))
            .FirstOrDefault(p => GetCollection(p) is { } collection && (matches == null || matches(collection)));
    }
}
