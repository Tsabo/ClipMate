using System.Runtime.InteropServices;
using System.Windows.Automation;
using ClipMate.UITests.Fixtures;
using ClipMate.UITests.PageObjects;

namespace ClipMate.UITests.Tests;

/// <summary>
/// View > Visibility, as in ClipMate 7: when another program takes focus, an Auto Hide window hides (unless QuickPaste
/// GoBack is on), a Normal one stays, and an Always On Top one stays on top and turns transparent if its
/// transparency is set. Explorer is the window under test, since it opens at startup.
/// <para>Takes the foreground. Writes nothing to the clipboard.</para>
/// </summary>
[ClassDataSource<AppFixture>(Shared = SharedType.None)]
public partial class WindowVisibilityTests(AppFixture appFixture)
{
    private const int _gwlExStyle = -20;
    private const int _wsExTopmost = 0x8;
    private const int _wsExLayered = 0x80000;

    [Test]
    public async Task AutoHide_AnotherProgramTakesFocus_Hides()
    {
        // Arrange
        var clipList = await StartAsync("preferences.explorer_visibility.mode=\"AutoHide\"");

        // Act
        using var other = await ForegroundTestWindow.OpenAsync();

        // Assert
        await Poll.UntilAsync(() => clipList.Title == null, "Explorer to hide");
    }

    [Test]
    public async Task AutoHide_GoBackOn_StaysUp()
    {
        // Arrange
        var clipList = await StartAsync("preferences.explorer_visibility.mode=\"AutoHide\"", "preferences.quick_paste_go_back=true", "preferences.log_level=\"Debug\"");

        // Act
        using var other = await ForegroundTestWindow.OpenAsync();

        // Assert
        await Poll.UntilAsync(() => appFixture.ReadLog().Contains("stays up when ClipMate loses focus: QuickPaste GoBack is on", StringComparison.Ordinal),
            "ClipMate to keep Explorer up");
        await Assert.That(clipList.Title).IsNotNull();
    }

    [Test]
    public async Task Normal_AnotherProgramTakesFocus_StaysUp()
    {
        // Arrange
        var clipList = await StartAsync();
        var window = MainWindowHandle();

        // Act
        using var other = await ForegroundTestWindow.OpenAsync();

        // Nothing happens to a Normal window, so give it the time an Auto Hide one takes to go
#pragma warning disable RS0030
        await Task.Delay(TimeSpan.FromSeconds(1));
#pragma warning restore RS0030

        // Assert
        await Assert.That(clipList.Title).IsNotNull();
        await Assert.That(GetWindowLongW(window, _gwlExStyle) & (_wsExTopmost | _wsExLayered)).IsEqualTo(0);
    }

    [Test]
    public async Task AlwaysOnTop_WithTransparency_IsTopmostAndTransparentOnlyWithoutFocus()
    {
        // Arrange
        var clipList = await StartAsync("preferences.explorer_visibility.mode=\"AlwaysOnTop\"", "preferences.explorer_visibility.alpha=120");
        var window = MainWindowHandle();
        await Assert.That(GetWindowLongW(window, _gwlExStyle) & _wsExTopmost).IsEqualTo(_wsExTopmost);

        // Act: another program takes focus
        using (await ForegroundTestWindow.OpenAsync())
        {
            // Assert
            await Poll.UntilAsync(() => (GetWindowLongW(window, _gwlExStyle) & _wsExLayered) != 0, "Explorer to turn transparent");
            await Assert.That(clipList.Title).IsNotNull();
        }

        // Act: back to ClipMate
        await Foreground.ActivateAsync(window, "Explorer");

        // Assert
        await Poll.UntilAsync(() => (GetWindowLongW(window, _gwlExStyle) & _wsExLayered) == 0, "Explorer to turn opaque");
    }

    // Starts ClipMate, puts Explorer in front and waits out ClipMate 7's half second after a window is shown
    private async Task<ClipListPage> StartAsync(params string[] settings)
    {
        await appFixture.StartAppAsync(new AppStartOptions { Settings = settings, SkipStartupCapture = true, WaitUntilCapturing = false });
        var clipList = new ClipListPage(appFixture.Process);
        await Poll.UntilAsync(() => clipList.Title != null, "Explorer to open");
        await Foreground.ActivateAsync(MainWindowHandle(), "Explorer");

        // ClipMate ignores losing focus for half a second after a window is shown, as ClipMate 7 does
#pragma warning disable RS0030
        await Task.Delay(TimeSpan.FromMilliseconds(700));
#pragma warning restore RS0030

        return clipList;
    }

    private nint MainWindowHandle() =>
        AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, appFixture.Process.Id))
            .Cast<AutomationElement>()
            .Where(p => p.Current.Name.StartsWith("ClipMate - Clipboard Manager", StringComparison.Ordinal))
            .Select(p => (nint)p.Current.NativeWindowHandle)
            .First();

    [LibraryImport("user32.dll")]
    private static partial int GetWindowLongW(nint window, int index);
}
