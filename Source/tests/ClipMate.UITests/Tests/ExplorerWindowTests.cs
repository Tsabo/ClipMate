using ClipMate.UITests.Fixtures;
using ClipMate.UITests.PageObjects;

namespace ClipMate.UITests.Tests;

/// <summary>
/// Explorer exits ClipMate when closed with Shift held, and trades places with Classic.
/// <para>Takes the foreground and the keyboard, so it runs with nothing else. Writes nothing to the clipboard.</para>
/// </summary>
[NotInParallel(SystemClipboard.ParallelKey)]
[ClassDataSource<AppFixture>(Shared = SharedType.None)]
public class ExplorerWindowTests(AppFixture appFixture)
{
    private const ushort _vkE = 0x45;
    private const ushort _vkF4 = 0x73;

    [Test]
    public async Task Closing_WithShiftHeld_ExitsClipMate()
    {
        // Arrange
        var explorer = await StartWithExplorerAsync();

        // Act
        await explorer.PressKeysInMainWindowAsync(Foreground.VkShift, Foreground.VkAlt, _vkF4);

        // Assert
        await Poll.UntilAsync(() => appFixture.Process.HasExited, "ClipMate to exit", TimeSpan.FromSeconds(15));
        await Assert.That(appFixture.Process.ExitCode).IsEqualTo(0);
    }

    [Test]
    public async Task SwitchView_ThereAndBack_LeavesOneWindowOpen()
    {
        // Arrange
        var explorer = await StartWithExplorerAsync();
        var classic = new ClipListPage(appFixture.Process, ClipListPage.ClassicTitle);

        // Act
        await explorer.PressKeysInMainWindowAsync(Foreground.VkControl, _vkE);
        await Poll.UntilAsync(() => explorer.Title == null && classic.Title != null, "Classic to take Explorer's place");
        await classic.PressKeysInMainWindowAsync(Foreground.VkControl, _vkE);
        await Poll.UntilAsync(() => explorer.Title != null, "Explorer to come back");

        // Assert
        await Poll.UntilAsync(() => classic.WindowCount == 1, "Classic to close", TimeSpan.FromSeconds(5));
    }

    private async Task<ClipListPage> StartWithExplorerAsync()
    {
        await appFixture.StartAppAsync(new AppStartOptions
        {
            Settings = ["preferences.initial_show_mode=\"Explorer\"", "preferences.log_level=\"Debug\""],
            SkipStartupCapture = true,
            WaitUntilCapturing = false,
        });

        var explorer = new ClipListPage(appFixture.Process);
        await Poll.UntilAsync(() => explorer.Title != null, "Explorer to open");

        return explorer;
    }
}
