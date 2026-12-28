using System.Diagnostics;
using System.Windows.Automation;
using ClipMate.UITests.Fixtures;

namespace ClipMate.UITests.PageObjects;

/// <summary>
/// The clip list in ClipMate's main window, driven through UI Automation.
/// <para>
/// Each row's automation name is its cells joined by "; ", starting with the format icons and the title, e.g.
/// "📁📄; C:\Users\me\AppData\Local\Temp\...; 600; 10/22/2026 7:10:02 AM -05:00; ...". Titles are truncated, so
/// match long content by its icons (<see cref="FilesIcon" />) rather than its text.
/// </para>
/// <para>
/// Selecting a row puts that clip on the clipboard ("Pick, Flip and Paste"). After capturing a clip, ClipMate also
/// copies the new clip back by itself once its selection settles, which can overwrite clipboard content a test set
/// in the meantime.
/// </para>
/// </summary>
/// <param name="app">ClipMate's process.</param>
/// <param name="windowTitle">What the window's caption starts with: Explorer's unless given.</param>
public class ClipListPage(Process app, string windowTitle = ClipListPage.ExplorerTitle)
{
    /// <summary>Icon shown on clips that carry a file list.</summary>
    public const string FilesIcon = "📁";

    /// <summary>Icon shown on clips that carry text.</summary>
    public const string TextIcon = "📄";

    /// <summary>Icon shown on clips that carry an image.</summary>
    public const string ImageIcon = "🖼";

    /// <summary>What Explorer's caption starts with.</summary>
    public const string ExplorerTitle = "ClipMate - Clipboard Manager";

    /// <summary>What Classic's caption starts with. Explorer's does too, so it must not be open.</summary>
    public const string ClassicTitle = "ClipMate";

    /// <summary>
    /// The first row whose automation name contains <paramref name="text" />, or null if none does (yet).
    /// The grid recreates its rows when a clip is added, so do not keep the result across captures.
    /// </summary>
    public AutomationElement? FindRow(string text)
    {
        return MainWindow()?.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem))
            .Cast<AutomationElement>()
            .FirstOrDefault(p => p.Current.Name.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Waits until a row containing <paramref name="text" /> is listed.
    /// </summary>
    public Task<AutomationElement> WaitForRowAsync(string text) =>
        Poll.UntilAsync(() => FindRow(text), $"a clip containing \"{text}\" in the clip list");

    /// <summary>
    /// Adds the row containing <paramref name="text" /> to the selection, as Ctrl+click does.
    /// </summary>
    public async Task AddToSelectionAsync(string text)
    {
        var row = await WaitForRowAsync(text);
        ((SelectionItemPattern)row.GetCurrentPattern(SelectionItemPattern.Pattern)).AddToSelection();
    }

    /// <summary>
    /// True when the row containing <paramref name="text" /> is listed and selected.
    /// </summary>
    public bool IsSelected(string text) =>
        FindRow(text) is { } row && ((SelectionItemPattern)row.GetCurrentPattern(SelectionItemPattern.Pattern)).Current.IsSelected;

    /// <summary>
    /// Closes the main window, as its close button does.
    /// </summary>
    public void Close() => ((WindowPattern)MainWindow()!.GetCurrentPattern(WindowPattern.Pattern)).Close();

    /// <summary>
    /// The main window's caption, or null when it isn't open.
    /// </summary>
    public string? Title => MainWindow()?.Current.Name;

    /// <summary>
    /// How many open windows' captions start with this page's title.
    /// </summary>
    public int WindowCount => MainWindows().Count();

    /// <summary>
    /// True when the main window shows a text element reading exactly <paramref name="text" />, such as a status bar
    /// message.
    /// </summary>
    public bool ShowsText(string text) =>
        MainWindow()?.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
            new PropertyCondition(AutomationElement.NameProperty, text))) != null;

    /// <summary>
    /// Clicks the main window's toolbar button named <paramref name="name" /> (e.g. "PowerPaste"), or its check button
    /// (e.g. "Append").
    /// </summary>
    public void ClickToolbarButton(string name)
    {
        var button = MainWindow()?.FindFirst(TreeScope.Descendants, new AndCondition(
                         new OrCondition(
                             new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                             new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox)),
                         new PropertyCondition(AutomationElement.NameProperty, name)))
                     ?? throw new InvalidOperationException($"No toolbar button named \"{name}\"");

        if (button.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke))
            ((InvokePattern)invoke).Invoke();
        else
            ((TogglePattern)button.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
    }

    /// <summary>
    /// Right-clicks the row containing <paramref name="rowText" /> with the mouse, as a user opens the clip list's context
    /// menu, and clicks the menu's item named <paramref name="name" />.
    /// </summary>
    public async Task ClickContextMenuItemAsync(string rowText, string name)
    {
        var window = MainWindow() ?? throw new InvalidOperationException("The main window is not open");
        await Foreground.ActivateAsync(window.Current.NativeWindowHandle, "ClipMate's main window");

        // A right-click made while the window is still settling can open no menu; right-click again until it is open
        var attempt = 0;
        var item = await Poll.UntilAsync(() =>
            {
                if (attempt++ % 10 == 0)
                    Foreground.RightClick((FindRow(rowText) ?? throw new InvalidOperationException($"No row containing \"{rowText}\"")).Current.BoundingRectangle);

                return AutomationElement.RootElement.FindFirst(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.ProcessIdProperty, app.Id),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem),
                    new PropertyCondition(AutomationElement.NameProperty, name)));
            },
            $"the context menu item \"{name}\"");

        ((InvokePattern)item.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }

    /// <summary>
    /// Opens the main menu along <paramref name="path" /> (e.g. "Edit", "Case Conversion", "UPPER CASE") with the mouse and
    /// clicks the last item. Items after the first are looked for only in the open menus, since a toolbar in the main window
    /// can hold an item of the same name, and match any control type, since the bars report a command that opens no submenu
    /// as something other than a menu item.
    /// </summary>
    public async Task ClickMenuItemAsync(params string[] path)
    {
        var window = MainWindow() ?? throw new InvalidOperationException("The main window is not open");
        await Foreground.ActivateAsync(window.Current.NativeWindowHandle, "ClipMate's main window");

        var previous = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, path[0])).Current.BoundingRectangle;
        Foreground.LeftClick(previous);

        foreach (var name in path.Skip(1))
        {
            // A click made while a menu is still opening can open nothing; click again until the next level is open
            var attempt = 0;
            var opener = previous;
            var item = await Poll.UntilAsync(() =>
                {
                    if (++attempt % 10 == 0)
                        Foreground.LeftClick(opener);

                    return window.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ClassNameProperty, "Popup"))
                        .Cast<AutomationElement>()
                        .Select(p => p.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name)))
                        .FirstOrDefault(p => p != null);
                },
                $"the menu item \"{name}\"", TimeSpan.FromSeconds(10));

            previous = item.Current.BoundingRectangle;
            Foreground.LeftClick(previous);
        }
    }

    /// <summary>
    /// Brings the main window to the foreground and presses a key combination there.
    /// </summary>
    public async Task PressKeysInMainWindowAsync(params ushort[] virtualKeys)
    {
        var window = MainWindow() ?? throw new InvalidOperationException("The main window is not open");
        await Foreground.ActivateAsync(window.Current.NativeWindowHandle, "ClipMate's main window");
        Foreground.PressKeys(virtualKeys);
    }

    // The caption gains " [Fragment [...]]" while Power Paste has a Fragment waiting
    private AutomationElement? MainWindow() => MainWindows().FirstOrDefault();

    private IEnumerable<AutomationElement> MainWindows() =>
        AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, app.Id))
            .Cast<AutomationElement>()
            .Where(p => p.Current.Name.StartsWith(windowTitle, StringComparison.Ordinal));

    /// <summary>
    /// Selects the row containing <paramref name="text" />, which copies that clip to the clipboard.
    /// The row is looked up afresh, so a reference made stale by a newer clip is never used.
    /// </summary>
    public async Task SelectAsync(string text)
    {
        var row = await WaitForRowAsync(text);
        ((SelectionItemPattern)row.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
    }
}
