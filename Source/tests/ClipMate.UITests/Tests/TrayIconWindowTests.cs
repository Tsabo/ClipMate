using System.Runtime.InteropServices;
using ClipMate.UITests.Fixtures;

namespace ClipMate.UITests.Tests;

/// <summary>
/// The hidden window behind the tray icon stays out of the Alt+Tab list.
/// <para>Writes nothing to the clipboard.</para>
/// </summary>
[ClassDataSource<AppFixture>(Shared = SharedType.None)]
public partial class TrayIconWindowTests(AppFixture appFixture)
{
    private const int _gwlExStyle = -20;
    private const int _wsExToolWindow = 0x80;
    private const int _wsExAppWindow = 0x40000;

    [Test]
    public async Task TrayIconWindow_AfterStartup_IsNotListedInAltTab()
    {
        // Arrange
        await appFixture.StartAppAsync(new AppStartOptions { SkipStartupCapture = true, WaitUntilCapturing = false });

        // Act
        nint window = 0;
        await Poll.UntilAsync(() => (window = FindTrayIconWindow()) != 0, "the tray icon's window to be shown");

        // Assert
        await Assert.That(GetWindowLongW(window, _gwlExStyle) & (_wsExToolWindow | _wsExAppWindow)).IsEqualTo(_wsExToolWindow);
    }

    private nint FindTrayIconWindow()
    {
        nint window = 0;
        while ((window = FindWindowExW(0, window, null, "TrayIconWindow")) != 0)
        {
            _ = GetWindowThreadProcessId(window, out var processId);
            if (processId == appFixture.Process.Id && IsWindowVisible(window))
                return window;
        }

        return 0;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint childAfter, string? className, string? title);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out int processId);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowLongW(nint window, int index);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);
}
