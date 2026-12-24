using DevExpress.Xpf.Bars;

namespace ClipMate.App.Services;

/// <summary>
/// A list of commands in DevExpress's Customize window that is worked out whenever the window asks for it.
/// </summary>
internal sealed class ToolbarCommandCategory : BarManagerCategory
{
    private readonly Func<IEnumerable<BarItem>> _items;

    public ToolbarCommandCategory(string name, Func<IEnumerable<BarItem>> items)
    {
        _items = items ?? throw new ArgumentNullException(nameof(items));
        Name = name;
        Caption = name;
    }

    /// <inheritdoc />
    public override List<BarItem> GetBarItems() => _items().ToList();
}
