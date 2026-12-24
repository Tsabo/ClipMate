using System.Collections.Specialized;
using System.IO;
using System.Text;
using System.Windows.Threading;
using DevExpress.Xpf.Bars;
using DevExpress.Xpf.Bars.Customization;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.Services;

/// <summary>
/// Keeps the changes a user makes to a window's toolbars with DevExpress's Customize window. DevExpress records them as
/// a list of changes to named buttons, so buttons that a later version adds still appear and changes to buttons it no
/// longer has are skipped. The main menu always keeps all its commands.
/// </summary>
public sealed class ToolbarLayout
{
    private readonly ToolbarCommands _commands;
    private readonly ILogger? _logger;
    private readonly BarManager _manager;
    private readonly HashSet<string> _menuNames = new(StringComparer.Ordinal);
    private readonly Action<string> _save;
    private ToolbarCommandList? _commandList;
    private CommandsCustomizationControl? _customizedControl;
    private bool _isBusy;
    private bool _isSavePending;
    private string _saved = string.Empty;

    /// <summary>
    /// Creates the layout of a window's toolbars, before the window is shown.
    /// </summary>
    /// <param name="manager">The window's bars.</param>
    /// <param name="save">Stores the changes, or an empty string when there are none.</param>
    /// <param name="logger">The window's log.</param>
    public ToolbarLayout(BarManager manager, Action<string> save, ILogger? logger)
    {
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        _save = save ?? throw new ArgumentNullException(nameof(save));
        _logger = logger;

        foreach (var bar in _manager.Bars)
            NameLinks(bar.ItemLinks, BarItemNames.ForBar(bar), bar.IsMainMenu);

        _commands = new ToolbarCommands(_manager);
    }

    /// <summary>
    /// Gets whether the user changed anything.
    /// </summary>
    public bool IsChanged => _manager.RuntimeCustomizations.Any(p => !IsOpeningNote(p));

    /// <summary>
    /// Shows the saved changes and stores new ones from then on. Call once the window has loaded, because DevExpress
    /// can't change toolbars before. A layout that can't be read leaves the toolbars as they come.
    /// </summary>
    public void Start(string layout)
    {
        // DevExpress creates each of these when first asked for, and needs them in this order
        var helper = _manager.CustomizationHelper;
        var customizations = _manager.RuntimeCustomizations;

        Restore(layout);
        _commands.AddCategories();
        customizations.CollectionChanged += OnCustomizationsChanged;
        helper.IsCustomizationModeChanged += (_, _) => QueueSave();
    }

    private void Restore(string layout)
    {
        if (string.IsNullOrWhiteSpace(layout))
            return;

        _isBusy = true;
        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(layout));
            _manager.RestoreLayoutFromStream(stream);
            KeepMainMenu();
            _saved = layout;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "The saved toolbar layout could not be read, so the toolbars are shown as they come");
            UndoAll();
        }
        finally
        {
            _isBusy = false;
        }
    }

    /// <summary>
    /// Opens DevExpress's Customize window.
    /// </summary>
    public void Customize()
    {
        _manager.CustomizationHelper.ShowCustomizationWindow();
        ShowCategories();
    }

    private void ShowCategories()
    {
        if (_manager.CustomizationHelper.CustomizationControl?.CommandsCustomizationControl is not { } control || control == _customizedControl)
            return;

        _customizedControl = control;
        _commandList = new ToolbarCommandList(control, _commands);
    }

    /// <summary>
    /// Puts every button back where it comes.
    /// </summary>
    public void Reset()
    {
        _isBusy = true;
        try
        {
            _manager.CustomizationHelper.CloseCustomizationWindow();
            UndoAll();
        }
        finally
        {
            _isBusy = false;
        }

        Save();
    }

    /// <summary>
    /// Stores the changes, if there are new ones.
    /// </summary>
    public void Save()
    {
        try
        {
            var layout = IsChanged ? Serialize() : string.Empty;
            if (layout == _saved)
                return;

            _saved = layout;
            _save(layout);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to save the toolbar layout");
        }
    }

    // DevExpress notes for every bar, as the window opens, that it isn't docked anywhere special
    private static bool IsOpeningNote(RuntimeCustomization customization) =>
        customization is RuntimePropertyCustomization { PropertyName: "DockInfo.ContainerName" } note && string.IsNullOrEmpty(note.NewValue as string);

    private string Serialize()
    {
        using var stream = new MemoryStream();
        _manager.SaveLayoutToStream(stream);
        return Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF');
    }

    private void UndoAll()
    {
        var customizations = _manager.RuntimeCustomizations;
        customizations.Undo(customizations.DefaultCustomizationIndex, true, false);
    }

    private void OnCustomizationsChanged(object? sender, NotifyCollectionChangedEventArgs e) => QueueSave();

    // Once DevExpress has finished the change, which can take several entries
    private void QueueSave()
    {
        if (_isBusy || _isSavePending)
            return;

        _isSavePending = true;
        _manager.Dispatcher.InvokeAsync(() =>
        {
            _isSavePending = false;
            _isBusy = true;
            try
            {
                KeepMainMenu();
            }
            finally
            {
                _isBusy = false;
            }

            Save();

            // A toolbar's right-click menu opens the window too
            ShowCategories();
            _commandList?.Refresh();
        }, DispatcherPriority.Background);
    }

    /// <summary>
    /// Takes back changes to the main menu: a command dragged from it onto a toolbar is added there and stays in the menu.
    /// </summary>
    private void KeepMainMenu()
    {
        var customizations = _manager.RuntimeCustomizations;
        for (var i = customizations.Count - 1; i >= customizations.DefaultCustomizationIndex; i--)
        {
            var customization = customizations[i];
            var container = (customization as RuntimeCollectionCustomization)?.ContainerName;
            if (!_menuNames.Contains(customization.TargetName ?? string.Empty) && !_menuNames.Contains(container ?? string.Empty))
                continue;

            // Where the menu bar is docked is up to the user
            if (customization is RuntimePropertyCustomization { PropertyName: { } property } && property.StartsWith("DockInfo", StringComparison.Ordinal))
                continue;

            // Adding a menu command to a toolbar names the command, but changes only the toolbar
            if (customization is RuntimeCopyLinkCustomization && !_menuNames.Contains(container ?? string.Empty))
                continue;

            customization.Undo();
            customizations.RemoveAt(i);
        }
    }

    /// <summary>
    /// Names every button by its place in the window, because DevExpress otherwise goes by position, and a change to one
    /// button would move to another when a later version adds or removes a button.
    /// </summary>
    private void NameLinks(BarItemLinkCollection links, string path, bool isMenu)
    {
        if (isMenu)
            _menuNames.Add(path);

        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in links.OfType<BarItemLink>())
        {
            if (link.Item is not { } item)
                continue;

            var name = BarItemNames.ForItem(item, path);
            for (var i = 2; !used.Add(name); i++)
                name = $"{BarItemNames.ForItem(item, path)}_{i}";

            if (string.IsNullOrEmpty(item.Name))
                item.Name = name;

            link.Name = $"{name}_Link";
            if (isMenu)
                _menuNames.Add(link.Name);

            if (item is BarSubItem subItem)
                NameLinks(subItem.ItemLinks, name, isMenu);
        }
    }
}
