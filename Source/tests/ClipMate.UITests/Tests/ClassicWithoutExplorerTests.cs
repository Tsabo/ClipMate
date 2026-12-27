using System.Windows.Automation;
using ClipMate.UITests.Fixtures;
using ClipMate.UITests.PageObjects;

namespace ClipMate.UITests.Tests;

/// <summary>
/// Classic's commands work when Explorer has never been opened, with Load Explorer at Startup off.
/// <para>Takes the foreground and the mouse, so it runs with nothing else. Writes nothing to the clipboard.</para>
/// </summary>
[NotInParallel(SystemClipboard.ParallelKey)]
[ClassDataSource<AppFixture>(Shared = SharedType.None)]
public class ClassicWithoutExplorerTests(AppFixture appFixture)
{
    [Test]
    public async Task Options_ExplorerNeverOpened_OpensTheDialog()
    {
        // Arrange
        var classic = await StartClassicAsync();

        // Act
        await classic.ClickMenuItemAsync("Tools", "Options...");

        // Assert
        await Poll.UntilAsync(() => FindWindow("Options") != null, "the Options dialog", TimeSpan.FromSeconds(8));
    }

    [Test]
    public async Task Exit_ExplorerNeverOpened_ExitsClipMate()
    {
        // Arrange
        var classic = await StartClassicAsync();

        // Act
        await classic.ClickMenuItemAsync("File", "Exit Program (Shut Down)");

        // Assert
        await Poll.UntilAsync(() => appFixture.Process.HasExited, "ClipMate to exit", TimeSpan.FromSeconds(15));
        await Assert.That(appFixture.Process.ExitCode).IsEqualTo(0);
    }

    private async Task<ClipListPage> StartClassicAsync()
    {
        await appFixture.StartAppAsync(new AppStartOptions
        {
            Settings = ["preferences.initial_show_mode=\"Classic\"", "preferences.load_explorer_at_startup=false", "preferences.log_level=\"Debug\""],
            SkipStartupCapture = true,
            WaitUntilCapturing = false,
        });

        var classic = new ClipListPage(appFixture.Process, ClipListPage.ClassicTitle);
        await Poll.UntilAsync(() => classic.Title != null, "Classic to open");

        return classic;
    }

    private AutomationElement? FindWindow(string title) => AutomationElement.RootElement.FindFirst(TreeScope.Descendants, new AndCondition(
        new PropertyCondition(AutomationElement.ProcessIdProperty, appFixture.Process.Id),
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window),
        new PropertyCondition(AutomationElement.NameProperty, title)));
}
