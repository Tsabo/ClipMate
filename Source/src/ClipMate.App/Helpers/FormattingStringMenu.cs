using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using DevExpress.Xpf.Bars;
using MenuItem = System.Windows.Controls.MenuItem;

namespace ClipMate.App.Helpers;

/// <summary>
/// Fills a <b>Select Formatting String</b> submenu with the QuickPaste formatting strings, with a check beside the
/// selected one. Picking one selects it for the next QuickPaste, as the QuickPaste toolbar's dropdown does.
/// </summary>
public static class FormattingStringMenu
{
    private const string _noneText = "(No formatting strings)";

    /// <summary>
    /// Fills a menu bar submenu. Call it from the submenu's <c>GetItemData</c>, so it shows the current list each time.
    /// </summary>
    public static void Populate(BarSubItem subItem, IConfigurationService configurationService, IQuickPasteService quickPasteService)
    {
        subItem.ItemLinks.Clear();

        var formats = configurationService.Configuration.Preferences.QuickPasteFormattingStrings;
        if (formats.Count == 0)
        {
            subItem.ItemLinks.Add(new BarButtonItem { Content = _noneText, IsEnabled = false });
            return;
        }

        var selected = quickPasteService.GetSelectedFormattingString();
        foreach (var format in formats)
        {
            var item = new BarCheckItem
            {
                Content = format.Title,
                IsChecked = IsSelected(format, selected),
            };

            item.ItemClick += (_, _) => quickPasteService.SelectFormattingString(format);
            subItem.ItemLinks.Add(item);
        }
    }

    /// <summary>
    /// Fills a context menu's submenu. Call it as the context menu opens.
    /// </summary>
    public static void Populate(MenuItem menuItem, IConfigurationService configurationService, IQuickPasteService quickPasteService)
    {
        menuItem.Items.Clear();

        var formats = configurationService.Configuration.Preferences.QuickPasteFormattingStrings;
        if (formats.Count == 0)
        {
            menuItem.Items.Add(new MenuItem { Header = _noneText, IsEnabled = false });
            return;
        }

        var selected = quickPasteService.GetSelectedFormattingString();
        foreach (var format in formats)
        {
            var item = new MenuItem
            {
                // A single underscore would be taken as an access key
                Header = format.Title.Replace("_", "__"),
                IsChecked = IsSelected(format, selected),
            };

            item.Click += (_, _) => quickPasteService.SelectFormattingString(format);
            menuItem.Items.Add(item);
        }
    }

    /// <summary>
    /// The selected formatting string is one of the configured ones, or a copy of one with the same title.
    /// </summary>
    internal static bool IsSelected(QuickPasteFormattingString format, QuickPasteFormattingString? selected) =>
        selected != null && (ReferenceEquals(format, selected) || format.Title == selected.Title);
}
