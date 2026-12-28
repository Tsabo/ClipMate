using System.IO;
using ClipMate.UITests.Fixtures;
using ClipMate.UITests.PageObjects;

namespace ClipMate.UITests.Tests;

/// <summary>
/// Closing Classic closes its preview for good. ClipMate goes on in the notification area.
/// <para>Opens a window, so it runs with nothing else. Writes nothing to the clipboard.</para>
/// </summary>
[NotInParallel(SystemClipboard.ParallelKey)]
[ClassDataSource<AppFixture>(Shared = SharedType.None)]
public class ClassicWindowTests(AppFixture appFixture)
{
    [Test]
    public async Task Closing_WithPreviewOpen_ClosesItsEditor()
    {
        // Arrange - the editor is a web page, whose browser holds this file open for as long as any page is
        var browserLock = Path.Combine(appFixture.DataDirectory, "WebView2", "EBWebView", "lockfile");
        await appFixture.StartAppAsync(new AppStartOptions
        {
            Settings =
            [
                "preferences.initial_show_mode=\"Classic\"", "preferences.load_explorer_at_startup=false", "preferences.classic_is_tacked=true",
                "preferences.classic_is_dropped_down=true",
            ],
            SkipStartupCapture = true,
            WaitUntilCapturing = false,
        });

        var classic = new ClipListPage(appFixture.Process, ClipListPage.ClassicTitle);
        await Poll.UntilAsync(() => classic.Title != null, "Classic to open");
        await Poll.UntilAsync(() => File.Exists(browserLock), "the preview's editor to start");

        // Act
        classic.Close();

        // Assert
        await Poll.UntilAsync(() => !File.Exists(browserLock), "the preview's editor to close");
        await Assert.That(appFixture.Process.HasExited).IsFalse();
    }
}
