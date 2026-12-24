using DevExpress.Xpf.Bars;

namespace ClipMate.App.Services;

/// <summary>
/// The fixed names of toolbar buttons and menu commands that a saved toolbar layout refers to.
/// </summary>
internal static class BarItemNames
{
    /// <summary>
    /// Gets the name of a bar, naming it after its caption if the window doesn't.
    /// </summary>
    public static string ForBar(Bar bar)
    {
        if (string.IsNullOrEmpty(bar.Name))
            bar.Name = ToIdentifier(bar.Caption?.ToString());

        return bar.Name;
    }

    /// <summary>
    /// Gets an item's own name, or one made from the menu it is in and its text.
    /// </summary>
    public static string ForItem(BarItem item, string path) => string.IsNullOrEmpty(item.Name)
        ? $"{path}_{ToIdentifier(item.Content?.ToString())}"
        : item.Name;

    private static string ToIdentifier(string? text)
    {
        var name = string.Concat((text ?? string.Empty).Where(char.IsAsciiLetterOrDigit));
        return name.Length == 0 ? "Item" : name;
    }
}
