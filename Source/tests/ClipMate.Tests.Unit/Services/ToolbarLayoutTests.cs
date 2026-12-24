using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using ClipMate.App.Services;
using CommunityToolkit.Mvvm.Input;
using DevExpress.Xpf.Bars;
using TUnit.Core.Executors;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// Changes toolbars the way DevExpress's Customize window does, then opens the window again from the saved layout.
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class ToolbarLayoutTests
{
    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Changes_AfterRestart_AreShownAgain()
    {
        // Arrange
        using var first = new Bars(string.Empty, "Delete", "Print", "Search", "Templates");

        // Act
        first.Remove("Delete");
        first.Hide("Search");
        first.Move("Print", "Templates");
        first.Finish();
        using var second = new Bars(first.Saved, "Delete", "Print", "Search", "Templates");

        // Assert
        await Assert.That(first.Shown).IsEqualTo("Templates,Print");
        await Assert.That(second.Shown).IsEqualTo("Templates,Print");
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task MenuCommandAddedToToolbar_AfterRestart_IsThereAndStillInTheMenu()
    {
        // Arrange
        using var first = new Bars(string.Empty, "Delete", "Print");

        // Act
        first.AddMenuCommand();
        first.Finish();
        using var second = new Bars(first.Saved, "Delete", "Print");

        // Assert
        await Assert.That(second.Shown).IsEqualTo("Delete,Print,Exit");
        await Assert.That(second.ShownInMenu).IsEqualTo("Rename,Exit,_Sort");
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Reset_PutsEverythingBackAndSavesNoLayout()
    {
        // Arrange
        using var bars = new Bars(string.Empty, "Delete", "Print", "Search", "Templates");
        bars.Remove("Delete");
        bars.Hide("Search");
        bars.Move("Print", "Templates");
        bars.Finish();

        // Act
        bars.Layout.Reset();
        bars.Finish();

        // Assert
        await Assert.That(bars.Shown).IsEqualTo("Delete,Print,Search,Templates");
        await Assert.That(bars.Saved).IsEmpty();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Reset_AfterRestart_PutsEverythingBack()
    {
        // Arrange
        using var first = new Bars(string.Empty, "Delete", "Print", "Search", "Templates");
        first.Remove("Delete");
        first.Move("Print", "Templates");
        first.Finish();
        using var second = new Bars(first.Saved, "Delete", "Print", "Search", "Templates");

        // Act
        second.Layout.Reset();
        second.Finish();

        // Assert
        await Assert.That(second.Shown).IsEqualTo("Delete,Print,Search,Templates");
        await Assert.That(second.Saved).IsEmpty();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Restore_LayoutOfAnotherVersion_ShowsNewButtonsAndSkipsMissingOnes()
    {
        // Arrange
        using var old = new Bars(string.Empty, "Delete", "Print", "Search", "Templates");
        old.Remove("Delete");
        old.Hide("Search");
        old.Finish();

        // Act: this version has a new first button and no longer has Print
        using var current = new Bars(old.Saved, "New", "Delete", "Search", "Templates");

        // Assert
        await Assert.That(current.Shown).IsEqualTo("New,Templates");
    }

    [Test]
    [Arguments("not a layout")]
    [Arguments("<XtraSerializer version=\"1.0\" application=\"BarManager\"><property name=\"$BarManager\"")]
    [TestExecutor<STAThreadExecutor>]
    public async Task Restore_DamagedLayout_ShowsTheToolbarAsItComes(string layout)
    {
        // Arrange
        using var bars = new Bars(layout, "Delete", "Print");

        // Act
        bars.Finish();

        // Assert
        await Assert.That(bars.Shown).IsEqualTo("Delete,Print");
        await Assert.That(bars.ShownInMenu).IsEqualTo("Rename,Exit,_Sort");
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Start_WithoutChanges_SavesNothing()
    {
        // Arrange
        using var bars = new Bars(string.Empty, "Delete", "Print");

        // Act
        bars.Layout.Save();

        // Assert
        await Assert.That(bars.Layout.IsChanged).IsFalse();
        await Assert.That(bars.Saved).IsEmpty();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task MainMenu_CommandRemoved_ComesBack()
    {
        // Arrange
        using var bars = new Bars(string.Empty, "Delete", "Print");

        // Act
        bars.RemoveMenuCommand();
        bars.Finish();

        // Assert
        await Assert.That(bars.ShownInMenu).IsEqualTo("Rename,Exit,_Sort");
        await Assert.That(bars.Saved).IsEmpty();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task NotOnToolbar_FollowsEveryChange()
    {
        // Arrange
        using var bars = new Bars(string.Empty, "Delete", "Print", "Search");

        // Act
        var before = bars.Listed(ToolbarCommands.NotOnToolbar);
        bars.Remove("Delete");
        bars.Hide("Search");
        var removed = bars.Listed(ToolbarCommands.NotOnToolbar);
        bars.AddMenuCommand();
        bars.Finish();
        var added = bars.Listed(ToolbarCommands.NotOnToolbar);
        using var restarted = new Bars(bars.Saved, "Delete", "Print", "Search");
        var restored = restarted.Listed(ToolbarCommands.NotOnToolbar);
        restarted.Layout.Reset();
        restarted.Finish();

        // Assert
        await Assert.That(before).IsEqualTo("Exit,Rename,Sort: Up");
        await Assert.That(removed).IsEqualTo("Delete,Exit,Rename,Search,Sort: Up");
        await Assert.That(added).IsEqualTo("Delete,Rename,Search,Sort: Up");
        await Assert.That(restored).IsEqualTo(added);
        await Assert.That(restarted.Listed(ToolbarCommands.NotOnToolbar)).IsEqualTo(before);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Categories_ListCommandsByMenu()
    {
        // Arrange
        using var bars = new Bars(string.Empty, "Delete", "Print");

        // Act and assert
        await Assert.That(bars.CategoryNames).IsEqualTo("Not on Toolbar,All Commands,File,Toolbar Only");
        await Assert.That(bars.Listed("File")).IsEqualTo("Exit,Rename,Sort: Up");
        await Assert.That(bars.Listed(ToolbarCommands.ToolbarOnly)).IsEqualTo("Delete,Print");
        await Assert.That(bars.Listed(ToolbarCommands.All)).IsEqualTo("Delete,Exit,Print,Rename,Sort: Up");
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Categories_ButtonAndMenuEntryOfOneCommand_AreListedOnceUnderTheMenu()
    {
        // Arrange
        using var bars = new Bars(string.Empty, "Leave", "Print");
        bars.GiveSameCommand("Leave", "Exit");

        // Act
        var before = bars.Listed(ToolbarCommands.NotOnToolbar);
        bars.Remove("Leave");

        // Assert
        await Assert.That(before).IsEqualTo("Rename,Sort: Up");
        await Assert.That(bars.Listed("File")).IsEqualTo("Leave,Rename,Sort: Up");
        await Assert.That(bars.Listed(ToolbarCommands.ToolbarOnly)).IsEqualTo("Print");
        await Assert.That(bars.Listed(ToolbarCommands.NotOnToolbar)).IsEqualTo("Leave,Rename,Sort: Up");
    }

    /// <summary>
    /// A window with a toolbar and a main menu with one submenu.
    /// </summary>
    private sealed class Bars : IDisposable
    {
        private const BindingFlags _any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private readonly BarManager _manager = new();
        private readonly BarSubItem _menu = new() { Content = "File" };
        private readonly Bar _toolbar = new() { Caption = "Main Toolbar" };
        private readonly Window _window;

        public Bars(string layout, params string[] buttons)
        {
            _manager.BeginInit();
            foreach (var item in buttons)
                _toolbar.Items.Add(new BarButtonItem { Name = item, Content = item });

            _menu.Items.Add(new BarButtonItem { Content = "Rename" });
            _menu.Items.Add(new BarButtonItem { Content = "Exit" });
            _menu.Items.Add(new BarItemSeparator());
            var subMenu = new BarSubItem { Content = "_Sort" };
            subMenu.Items.Add(new BarButtonItem { Content = "Up" });
            _menu.Items.Add(subMenu);
            var mainMenu = new Bar { Caption = "Main Menu", IsMainMenu = true };
            mainMenu.Items.Add(_menu);
            _manager.Bars.Add(_toolbar);
            _manager.Bars.Add(mainMenu);
            _manager.EndInit();

            Layout = new ToolbarLayout(_manager, p => Saved = p, null);
            // DevExpress keeps one set of changes per window
            _window = new Window
            {
                Content = _manager, Width = 700, Height = 200, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
            };

            _window.Show();
            Finish();
            Layout.Start(layout);
            Finish();
        }

        public ToolbarLayout Layout { get; }

        public string Saved { get; private set; } = string.Empty;

        public string Shown => ShownIn(_toolbar.ItemLinks);

        public string ShownInMenu => ShownIn(_menu.ItemLinks);

        public string CategoryNames => string.Join(",", OwnCategories.Select(NameOf));

        // DevExpress has two of its own
        private IEnumerable<BarManagerCategory> OwnCategories => _manager.Categories.OfType<ToolbarCommandCategory>().OrderBy(p => p.Caption, StringComparer.Ordinal);

        public void Dispose() => _window.Close();

        public string Listed(string category) => string.Join(",", OwnCategories.Single(p => NameOf(p) == category).GetBarItems().Select(p => p.CustomizationContent ?? p.Content));

        public void GiveSameCommand(string button, string menuEntry)
        {
            var command = new RelayCommand(() => { });
            Link(_toolbar.ItemLinks, button).Item.Command = command;
            Link(_menu.ItemLinks, menuEntry).Item.Command = command;
        }

        // Without the number that puts them in order
        private static string NameOf(BarManagerCategory category) => category.Caption[3..];

        public void Remove(string name) => Change("OnRemoveLink", Link(_toolbar.ItemLinks, name), true);

        public void RemoveMenuCommand() => Change("OnRemoveLink", Link(_menu.ItemLinks, "Exit"), true);

        public void Hide(string name) => Change("OnChangeLinkIsVisible", Link(_toolbar.ItemLinks, name), false);

        public void Move(string name, string after) =>
            Change("OnMoveLink", Link(_toolbar.ItemLinks, name), _toolbar, Link(_toolbar.ItemLinks, after), -1, true);

        public void AddMenuCommand() =>
            Change("OnCopyLink", Link(_menu.ItemLinks, "Exit").Item, _toolbar, _toolbar.ItemLinks.OfType<BarItemLink>().Last(), -1, true, false);

        /// <summary>
        /// Lets the queued work, such as saving, run.
        /// </summary>
        public void Finish() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static string ShownIn(BarItemLinkCollection links) =>
            string.Join(",", links.OfType<BarItemLink>().Where(p => p is { IsVisible: true, IsRemoved: false, Item.Content: not null }).Select(p => p.Item.Content));

        private static BarItemLink Link(BarItemLinkCollection links, string name) =>
            links.OfType<BarItemLink>().First(p => Equals(p.Item.Content, name) && !p.IsRemoved);

        // The Customize window and dragging both make their changes here
        private void Change(string method, params object?[] arguments)
        {
            var helper = _manager.CustomizationHelper;
            var strategy = helper.GetType().GetProperty("Strategy", _any)!.GetValue(helper)!;
            strategy.GetType().GetMethod(method, _any)!.Invoke(strategy, arguments);
        }
    }
}
