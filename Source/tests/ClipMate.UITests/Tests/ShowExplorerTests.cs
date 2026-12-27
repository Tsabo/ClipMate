using System.Runtime.InteropServices;
using ClipMate.UITests.Fixtures;

namespace ClipMate.UITests.Tests;

/// <summary>
/// Opening Explorer from the tray after ClipMate started without a window: its hotkey works at once, and preparing
/// Explorer in the background shows nothing and takes no focus.
/// <para>Takes the foreground and a hotkey, so it runs with nothing else. Writes nothing to the clipboard.</para>
/// </summary>
[NotInParallel(SystemClipboard.ParallelKey)]
[ClassDataSource<AppFixture>(Shared = SharedType.None)]
public partial class ShowExplorerTests(AppFixture appFixture)
{
    private const string _hotkeySetting = "hotkeys.activate=\"Ctrl+Alt+Shift+F9\"";
    private static readonly ushort[] _hotkey = [0x11, 0x12, 0x10, 0x78];

    [Test]
    [Arguments("true")]
    [Arguments("false")]
    public async Task ShowWindowHotkey_ExplorerNeverShown_OpensExplorer(string loadAtStartup)
    {
        // Arrange
        await StartInTrayAsync(loadAtStartup);

        // Act
        Foreground.PressKeys(_hotkey);

        // Assert
        await Poll.UntilAsync(IsExplorerInForeground, "Explorer to open");
    }

    [Test]
    public async Task Preparing_WhileAnotherProgramHasFocus_ShowsNothingAndTakesNoFocus()
    {
        // Arrange - after the first run, which opens Explorer
        ForegroundTestWindow? other = null;
        var options = InTray("true") with { AfterFirstRun = async _ => other = await ForegroundTestWindow.OpenAsync() };
        try
        {
            // Act
            await appFixture.StartAppAsync(options);
            var seen = new HashSet<string>();
            var tookFocus = false;
            await Poll.UntilAsync(() =>
            {
                var windows = VisibleWindows();
                seen.UnionWith(windows.Select(p => p.Title));

                // The tray icon's own window can take the focus as startup ends, whether or not Explorer is prepared
                var foreground = GetForegroundWindow();
                tookFocus |= windows.Any(p => p.Handle == foreground && p.Title != "TrayIconWindow");
                return appFixture.ReadLog().Contains("Explorer prepared", StringComparison.Ordinal);
            }, "Explorer to be prepared");

            // Assert
            await Assert.That(seen.Where(p => p.StartsWith("ClipMate - ", StringComparison.Ordinal))).IsEmpty();
            await Assert.That(tookFocus).IsFalse();
        }
        finally
        {
            other?.Dispose();
        }
    }

    [Test]
    public async Task ShowWindowHotkey_AfterPreparing_OpensExplorerWhereItWas()
    {
        // Arrange
        await StartInTrayAsync("true", "preferences.explorer_window.left=120", "preferences.explorer_window.top=90",
            "preferences.explorer_window.width=1100", "preferences.explorer_window.height=640", "preferences.explorer_window.window_state=\"Maximized\"");

        await Poll.UntilAsync(() => appFixture.ReadLog().Contains("Explorer prepared", StringComparison.Ordinal), "Explorer to be prepared");

        // Act
        Foreground.PressKeys(_hotkey);
        await Poll.UntilAsync(IsExplorerInForeground, "Explorer to open");

        // Assert
        await Assert.That(IsZoomed(GetForegroundWindow())).IsTrue();
    }

    [Test]
    [Arguments("true")]
    [Arguments("false")]
    public async Task ShowWindowHotkey_ClipSelectedBeforeExplorerExisted_LoadsItInTheEditor(string loadAtStartup)
    {
        // Arrange - the selection is announced once it has settled for 400 ms, with no editor there yet
        await StartInTrayAsync(loadAtStartup);
#pragma warning disable RS0030
        await Task.Delay(TimeSpan.FromSeconds(1.5));
#pragma warning restore RS0030

        // Act
        Foreground.PressKeys(_hotkey);
        await Poll.UntilAsync(IsExplorerInForeground, "Explorer to open");

        // Assert - the editor is a web page, which UI Automation doesn't read, so this goes by the log
        await Poll.UntilAsync(() => appFixture.ReadLog().Contains("[ClipViewer] Default tab selected and load complete", StringComparison.Ordinal),
            "the selected clip to be loaded in the editor", TimeSpan.FromSeconds(10));
    }

    private Task StartInTrayAsync(string loadAtStartup, params string[] settings) => appFixture.StartAppAsync(InTray(loadAtStartup, settings));

    private static AppStartOptions InTray(string loadAtStartup, params string[] settings) => new()
    {
        Settings =
        [
            "preferences.initial_show_mode=\"Nothing\"", $"preferences.load_explorer_at_startup={loadAtStartup}",
            "preferences.log_level=\"Debug\"", _hotkeySetting, .. settings,
        ],
        SkipStartupCapture = true,
        WaitUntilCapturing = false,
    };

    private bool IsExplorerInForeground() => VisibleWindows()
        .Any(p => p.Handle == GetForegroundWindow() && p.Title.StartsWith("ClipMate - ", StringComparison.Ordinal));

    private List<(nint Handle, string Title)> VisibleWindows()
    {
        var windows = new List<(nint, string)>();
        nint window = 0;
        while ((window = FindWindowExW(0, window, null, null)) != 0)
        {
            _ = GetWindowThreadProcessId(window, out var processId);
            if (processId != appFixture.Process.Id || !IsWindowVisible(window))
                continue;

            var title = new char[256];
            var length = GetWindowTextW(window, title, title.Length);
            windows.Add((window, new string(title, 0, length)));
        }

        return windows;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint childAfter, string? className, string? title);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out int processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsZoomed(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetWindowTextW(nint window, [Out] char[] text, int count);
}
