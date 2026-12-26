using ClipMate.App.Models.TreeNodes;
using ClipMate.App.Services;
using ClipMate.App.ViewModels;
using DevExpress.Xpf.Bars;

namespace ClipMate.App.Helpers;

/// <summary>
/// The menu of collections under the toolbar's Select Collection button.
/// </summary>
public static class SelectCollectionMenu
{
    /// <summary>
    /// Fills the menu with the collections in the tree's order, the current one checked. Call it as the menu opens.
    /// </summary>
    public static void Populate(PopupMenu menu, CollectionTreeViewModel tree) =>
        Populate(menu, tree, tree.SelectedNode, p => tree.SelectedNode = p);

    /// <summary>
    /// Fills the menu with the collections in the tree's order.
    /// </summary>
    /// <param name="menu">The menu, as it opens.</param>
    /// <param name="tree">The collections.</param>
    /// <param name="current">The one to check.</param>
    /// <param name="select">Called with the one the user chooses.</param>
    /// <param name="includesTrash">Whether each Database's Trashcan is listed too.</param>
    public static void Populate(PopupMenu menu, CollectionTreeViewModel tree, TreeNodeBase? current, Action<TreeNodeBase> select, bool includesTrash = false)
    {
        var databases = tree.RootNodes.OfType<DatabaseTreeNode>().ToList();
        if (databases.Count == 0)
            return;

        menu.Items.Clear();
        foreach (var database in databases)
        {
            if (databases.Count > 1)
                menu.Items.Add(new BarButtonItem { Content = database.Name, IsEnabled = false });

            foreach (var node in CollectionTreeNavigator.Flatten(database.Children)
                         .Where(p => CollectionTreeNavigator.GetCollection(p) != null || (includesTrash && p is TrashcanVirtualCollectionNode)))
            {
                var item = new BarCheckItem
                {
                    Content = node.Name,
                    IsChecked = node == current,
                    Glyph = new EmojiIconSourceExtension(node.Icon) { Size = 16 }.ProvideValue(null!) as System.Windows.Media.ImageSource,
                };

                item.ItemClick += (_, _) => select(node);
                menu.Items.Add(item);
            }
        }
    }
}
