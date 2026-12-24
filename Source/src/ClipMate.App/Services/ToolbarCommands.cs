using System.Windows.Data;
using DevExpress.Xpf.Bars;

namespace ClipMate.App.Services;

/// <summary>
/// The commands that DevExpress's Customize window offers for a window's toolbars, listed by menu. A command that has
/// both a button and a menu entry is listed once, as the button.
/// </summary>
internal sealed class ToolbarCommands
{
    internal const string All = "All Commands";
    internal const string NotOnToolbar = "Not on Toolbar";
    internal const string ToolbarOnly = "Toolbar Only";

    private readonly List<(BarItem Item, string Category)> _commands = [];
    private readonly BarManager _manager;

    public ToolbarCommands(BarManager manager)
    {
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));

        foreach (var item in _manager.Bars.Where(p => !p.IsMainMenu).SelectMany(p => ItemsOf(p.ItemLinks)))
            _commands.Add((item, ToolbarOnly));

        foreach (var menu in _manager.Bars.Where(p => p.IsMainMenu).SelectMany(p => ItemsOf(p.ItemLinks)).OfType<BarSubItem>())
            AddMenu(menu, TextOf(menu), string.Empty);

        CategoryNames = _commands.Select(p => p.Category).Where(p => p != ToolbarOnly).Prepend(All).Prepend(NotOnToolbar).Append(ToolbarOnly).Distinct().ToList();
    }

    /// <summary>
    /// Gets the names of the categories, in the order to show them.
    /// </summary>
    public IReadOnlyList<string> CategoryNames { get; }

    /// <summary>
    /// Adds the categories to DevExpress's own two, which list every item of the window, submenus included.
    /// </summary>
    public void AddCategories()
    {
        var categories = _manager.Categories;
        for (var i = 0; i < CategoryNames.Count; i++)
        {
            var name = CategoryNames[i];
            categories.Add(new ToolbarCommandCategory(ToCaption(i, name), () => GetItems(name)));
        }
    }

    /// <summary>
    /// Gets the name of a category from the caption DevExpress shows for it, or null for one of DevExpress's own.
    /// </summary>
    public string? FindCategoryName(string caption) =>
        CategoryNames.Where((name, i) => caption.Trim('[', ']') == ToCaption(i, name)).FirstOrDefault();

    // DevExpress sorts the categories by caption
    private static string ToCaption(int index, string name) => $"{index:00} {name}";

    /// <summary>
    /// The commands of a category, as they are now.
    /// </summary>
    internal IEnumerable<BarItem> GetItems(string category) => category switch
    {
        NotOnToolbar => GetItemsNotOnToolbar(),
        All => GetItems().Select(p => p.Item),
        var _ => GetItems().Where(p => p.Category == category).Select(p => p.Item),
    };

    private IEnumerable<BarItem> GetItemsNotOnToolbar()
    {
        var shown = _manager.Bars.Where(p => p is { IsMainMenu: false, Visible: true, IsRemoved: false })
            .SelectMany(p => p.ItemLinks.OfType<BarItemLink>())
            .Where(p => p is { IsVisible: true, IsRemoved: false, Item: not null })
            .Select(p => KeyOf(p.Item))
            .ToHashSet();

        return GetItems().Where(p => !shown.Contains(KeyOf(p.Item))).Select(p => p.Item);
    }

    /// <summary>
    /// The commands in alphabetical order, each once. A button is listed under the menu that has the same command.
    /// </summary>
    private IEnumerable<(BarItem Item, string Category)> GetItems() =>
        _commands.GroupBy(p => KeyOf(p.Item))
            .Select(p => (p.First().Item, p.Select(command => command.Category).FirstOrDefault(name => name != ToolbarOnly) ?? ToolbarOnly))
            .OrderBy(p => p.Item1.CustomizationContent as string ?? TextOf(p.Item1), StringComparer.CurrentCultureIgnoreCase);

    /// <param name="menu">The menu or submenu.</param>
    /// <param name="category">The menu's name.</param>
    /// <param name="path">The submenu's name with a colon, which a command like "Monitor 3" needs on its own.</param>
    private void AddMenu(BarSubItem menu, string category, string path)
    {
        foreach (var item in ItemsOf(menu.ItemLinks))
        {
            if (item is BarSubItem subMenu)
            {
                AddMenu(subMenu, category, $"{TextOf(subMenu)}: ");
                continue;
            }

            if (path.Length > 0)
                item.CustomizationContent = path + TextOf(item);

            _commands.Add((item, category));
        }
    }

    private static IEnumerable<BarItem> ItemsOf(BarItemLinkCollection links) =>
        links.OfType<BarItemLink>().Select(p => p.Item).Where(p => p != null && TextOf(p).Length > 0);

    private static string TextOf(BarItem item) => (item.Content as string ?? string.Empty).Replace("_", string.Empty);

    /// <summary>
    /// What an item does, which is the same for a button and the menu entry of the same command.
    /// </summary>
    private static object KeyOf(BarItem item)
    {
        if (item.Command is { } command)
            return (command, item.CommandParameter?.ToString());

        return BindingOperations.GetBinding(item, BarCheckItem.IsCheckedProperty)?.Path?.Path is { Length: > 0 } path
            ? path
            : item;
    }
}
