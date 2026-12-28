using System.Runtime.InteropServices;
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
public partial class ClassicWithoutExplorerTests(AppFixture appFixture)
{
    private const uint _wmWtsSessionChange = 0x02B1;
    private const nint _wtsSessionLock = 7;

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

    [Test]
    public async Task ScreenLock_ExplorerNeverOpened_IsNoticed()
    {
        // Arrange
        await StartClassicAsync();
        await Poll.UntilAsync(() => appFixture.ReadLog().Contains("Session monitoring started", StringComparison.Ordinal),
            "ClipMate to ask Windows to be told", TimeSpan.FromSeconds(3));

        // Act - locking the computer can't be part of a test, so ClipMate's windows get the message Windows would send
        PostToAllWindows(_wmWtsSessionChange, _wtsSessionLock);

        // Assert
        await Poll.UntilAsync(() => appFixture.ReadLog().Contains("Session locked", StringComparison.Ordinal), "ClipMate to notice", TimeSpan.FromSeconds(5));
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

    private void PostToAllWindows(uint message, nint wParam)
    {
        nint window = 0;
        while ((window = FindWindowExW(0, window, null, null)) != 0)
        {
            _ = GetWindowThreadProcessId(window, out var processId);
            if (processId == appFixture.Process.Id)
                PostMessageW(window, message, wParam, 0);
        }
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint childAfter, string? className, string? title);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out int processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint window, uint message, nint wParam, nint lParam);
}
