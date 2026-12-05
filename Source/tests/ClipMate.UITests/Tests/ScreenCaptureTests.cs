using System.Windows;
using System.Windows.Automation;
using ClipMate.UITests.Fixtures;
using ClipMate.UITests.PageObjects;

namespace ClipMate.UITests.Tests;

/// <summary>
/// Screen capture, as in ClipMate 7: Area (a rectangle dragged on a frozen picture of the screen), Object (the window
/// clicked) and the whole-screen commands each save an image clip and leave the image on the clipboard; Escape
/// cancels. Sizes are physical pixels, so the tests move the mouse per-monitor DPI aware.
/// <para>Uses the real, shared clipboard and puts its previous content back afterwards. Takes over the mouse.</para>
/// </summary>
[ClassDataSource<AppFixture>(Shared = SharedType.None)]
[NotInParallel(SystemClipboard.ParallelKey)]
public class ScreenCaptureTests(AppFixture appFixture)
{
    private const string _areaHotkey = "Ctrl+Alt+Shift+F10";
    private const string _objectHotkey = "Ctrl+Alt+Shift+F11";
    private const string _overlayTitle = "ClipMate Screen Capture";

    [Test]
    public async Task Area_DraggedRectangle_IsSavedAndOnTheClipboard()
    {
        var backup = SystemClipboard.Backup();
        try
        {
            await StartAsync();
            var clipList = new ClipListPage(appFixture.Process);

            await PhysicalScreen.RunAsync(async () =>
            {
                // Act: drag 200×150 physical pixels on the overlay of the main monitor
                PressAreaHotkey();
                var overlay = await WaitForOverlayAsync();
                var bounds = overlay.Current.BoundingRectangle;
                var (x, y) = ((int)bounds.Left + 100, (int)bounds.Top + 100);
                await Foreground.DragAsync(x, y, x + 200, y + 150);
            });

            // Assert
            await clipList.WaitForRowAsync("Image 200×150");
            await Poll.UntilAsync(() => SystemClipboard.IsOwnedBy(appFixture.Process), "the picture on the clipboard");
            await Assert.That(SystemClipboard.TryGetRawFormatNames()).Contains("PNG");
            await Poll.UntilAsync(() => FindOverlay() == null, "the overlay to close");
            await Poll.UntilAsync(() => clipList.Title != null, "ClipMate's window to come back");
        }
        finally
        {
            SystemClipboard.Restore(backup);
        }
    }

    [Test]
    public async Task Object_ClickedWindow_IsSavedAtItsVisibleSize()
    {
        var backup = SystemClipboard.Backup();
        try
        {
            await StartAsync();
            var clipList = new ClipListPage(appFixture.Process);
            using var target = await ForegroundTestWindow.OpenAsync();

            var expected = string.Empty;
            await PhysicalScreen.RunAsync(async () =>
            {
                var frame = PhysicalScreen.GetVisibleFrame(target.Handle);
                expected = $"Image {frame.Width}×{frame.Height}";

                // Act: the Object hotkey, then a click in the middle of the test window, seen on the frozen picture
                PressObjectHotkey();
                await WaitForOverlayAsync();
                Foreground.LeftClickAt(frame.Left + frame.Width / 2, frame.Top + frame.Height / 2);
            });

            // Assert
            await clipList.WaitForRowAsync(expected);
        }
        finally
        {
            SystemClipboard.Restore(backup);
        }
    }

    [Test]
    public async Task Area_Escape_CancelsWithoutAClip()
    {
        var backup = SystemClipboard.Backup();
        try
        {
            // Arrange: text on the clipboard, so a picture already there isn't taken for a capture
            SystemClipboard.OnSta(() => Clipboard.SetText("No picture here"));
            await StartAsync();
            var clipList = new ClipListPage(appFixture.Process);

            // Act
            PressAreaHotkey();
            await WaitForOverlayAsync();
            Foreground.PressKey(Foreground.VkEscape);

            // Assert
            await Poll.UntilAsync(() => FindOverlay() == null, "the overlay to close");
            await Poll.UntilAsync(() => clipList.Title != null, "ClipMate's window to come back");
            await Assert.That(clipList.FindRow("Image ")).IsNull();
        }
        finally
        {
            SystemClipboard.Restore(backup);
        }
    }

    [Test]
    public async Task Desktop_FromTheMenu_IsSaved()
    {
        var backup = SystemClipboard.Backup();
        try
        {
            await StartAsync();
            var clipList = new ClipListPage(appFixture.Process);

            // Act
            await clipList.ClickMenuItemAsync("Edit", "Screen Capture", "Desktop");

            // Assert
            await clipList.WaitForRowAsync("Image ");
            await Poll.UntilAsync(() => SystemClipboard.IsOwnedBy(appFixture.Process), "the picture on the clipboard");
        }
        finally
        {
            SystemClipboard.Restore(backup);
        }
    }

    private Task StartAsync() =>
        appFixture.StartAppAsync($"hotkeys.screen_capture=\"{_areaHotkey}\"", $"hotkeys.screen_capture_object=\"{_objectHotkey}\"");

    private static void PressAreaHotkey() =>
        Foreground.PressKeys(Foreground.VkControl, Foreground.VkAlt, Foreground.VkShift, Foreground.VkF10);

    private static void PressObjectHotkey() =>
        Foreground.PressKeys(Foreground.VkControl, Foreground.VkAlt, Foreground.VkShift, Foreground.VkF11);

    private Task<AutomationElement> WaitForOverlayAsync() => Poll.UntilAsync(FindOverlay, "the screen capture overlay");

    // The overlay on the main monitor, which holds the screen's origin
    private AutomationElement? FindOverlay() =>
        AutomationElement.RootElement.FindAll(TreeScope.Children, new AndCondition(
                new PropertyCondition(AutomationElement.ProcessIdProperty, appFixture.Process.Id),
                new PropertyCondition(AutomationElement.NameProperty, _overlayTitle)))
            .Cast<AutomationElement>()
            .OrderBy(p => Math.Abs(p.Current.BoundingRectangle.Left) + Math.Abs(p.Current.BoundingRectangle.Top))
            .FirstOrDefault();
}
