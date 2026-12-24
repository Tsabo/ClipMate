using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DevExpress.Xpf.Bars.Customization;
using ListBox = System.Windows.Controls.ListBox;
using ListBoxItem = System.Windows.Controls.ListBoxItem;

namespace ClipMate.App.Services;

/// <summary>
/// The Commands tab of DevExpress's Customize window: shows ClipMate's categories instead of DevExpress's own two, and
/// lists the commands again when a toolbar changes. If DevExpress renames its lists, the tab stays as DevExpress has it.
/// </summary>
internal sealed class ToolbarCommandList
{
    private readonly ListBox? _categories;
    private readonly ToolbarCommands _commands;
    private readonly DispatcherTimer _refresh;

    /// <param name="control">The Commands tab.</param>
    /// <param name="commands">The categories to show.</param>
    public ToolbarCommandList(CommandsCustomizationControl control, ToolbarCommands commands)
    {
        ArgumentNullException.ThrowIfNull(control);
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _categories = control.FindName("categoriesList") as ListBox;
        _refresh = new DispatcherTimer(DispatcherPriority.Background, control.Dispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
        _refresh.Tick += (_, _) => RefreshWhenReleased();

        control.Loaded += (_, _) => ShowCategories();
        control.Unloaded += (_, _) => _refresh.Stop();
        ShowCategories();
    }

    /// <summary>
    /// Lists the commands of the selected category again, once the mouse has let go of the one being dragged.
    /// </summary>
    public void Refresh() => _refresh.Start();

    private void ShowCategories()
    {
        if (_categories?.Items.OfType<string>().ToList() is not { Count: > 0 } shown)
            return;

        // DevExpress goes by position, so its own two stay where they are, out of sight
        _categories.Items.Clear();
        foreach (var item in shown)
        {
            var name = _commands.FindCategoryName(item);
            _categories.Items.Add(new ListBoxItem { Content = name ?? item, Visibility = name == null ? Visibility.Collapsed : Visibility.Visible });
        }

        _categories.SelectedItem = _categories.Items.OfType<ListBoxItem>().FirstOrDefault(p => p.Visibility == Visibility.Visible);
    }

    private void RefreshWhenReleased()
    {
        if (Mouse.LeftButton == MouseButtonState.Pressed)
            return;

        _refresh.Stop();
        if (_categories is not { SelectedIndex: >= 0 and var selected })
            return;

        _categories.SelectedIndex = -1;
        _categories.SelectedIndex = selected;
    }
}
