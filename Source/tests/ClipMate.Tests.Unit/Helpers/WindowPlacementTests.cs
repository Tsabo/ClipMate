using System.Windows;
using ClipMate.App.Helpers;
using ClipMate.Core.Models.Configuration;
using TUnit.Core.Executors;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// The Explorer window opens where it was last time, unless that place is on a monitor that is gone.
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class WindowPlacementTests
{
    private static readonly Rect[] _oneMonitor = [new(0, 0, 1920, 1040)];

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Restore_SavedPlaceOnAMonitor_PutsTheWindowThere()
    {
        // Arrange
        var window = new Window { Width = 1000, Height = 525, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var saved = new WindowStateConfiguration { Left = 100, Top = 50, Width = 1200, Height = 700 };

        // Act
        var restored = WindowPlacement.Restore(window, saved, _oneMonitor);

        // Assert
        await Assert.That(restored).IsTrue();
        await Assert.That(window.WindowStartupLocation).IsEqualTo(WindowStartupLocation.Manual);
        await Assert.That(window.Left).IsEqualTo(100);
        await Assert.That(window.Top).IsEqualTo(50);
        await Assert.That(window.Width).IsEqualTo(1200);
        await Assert.That(window.Height).IsEqualTo(700);
        await Assert.That(window.WindowState).IsEqualTo(WindowState.Normal);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Restore_SavedMaximized_IsMaximized()
    {
        // Arrange
        var window = new Window();
        var saved = new WindowStateConfiguration { Left = 100, Top = 50, Width = 1200, Height = 700, WindowState = "Maximized" };

        // Act
        WindowPlacement.Restore(window, saved, _oneMonitor);

        // Assert
        await Assert.That(window.WindowState).IsEqualTo(WindowState.Maximized);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Restore_SavedMinimized_IsNormal()
    {
        // Arrange
        var window = new Window();
        var saved = new WindowStateConfiguration { Left = 100, Top = 50, Width = 1200, Height = 700, WindowState = "Minimized" };

        // Act
        WindowPlacement.Restore(window, saved, _oneMonitor);

        // Assert
        await Assert.That(window.WindowState).IsEqualTo(WindowState.Normal);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Restore_MonitorUnplugged_LeavesTheWindowCentered()
    {
        // Arrange - saved on a second monitor to the right that is no longer there
        var window = new Window { WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var saved = new WindowStateConfiguration { Left = 2200, Top = 100, Width = 1000, Height = 600 };

        // Act
        var restored = WindowPlacement.Restore(window, saved, _oneMonitor);

        // Assert
        await Assert.That(restored).IsFalse();
        await Assert.That(window.WindowStartupLocation).IsEqualTo(WindowStartupLocation.CenterScreen);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Restore_NothingSaved_LeavesTheWindowCentered()
    {
        // Arrange
        var window = new Window { WindowStartupLocation = WindowStartupLocation.CenterScreen };

        // Act
        var restored = WindowPlacement.Restore(window, new WindowStateConfiguration(), _oneMonitor);

        // Assert
        await Assert.That(restored).IsFalse();
        await Assert.That(window.WindowStartupLocation).IsEqualTo(WindowStartupLocation.CenterScreen);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Restore_SavedSmallerThanTheMinimum_IsTheMinimum()
    {
        // Arrange
        var window = new Window { MinWidth = 1000, MinHeight = 545 };
        var saved = new WindowStateConfiguration { Left = 0, Top = 0, Width = 400, Height = 300 };

        // Act
        WindowPlacement.Restore(window, saved, _oneMonitor);

        // Assert
        await Assert.That(window.Width).IsEqualTo(1000);
        await Assert.That(window.Height).IsEqualTo(545);
    }

    [Test]
    public async Task IsOnAMonitor_OnlyTitleBarCornerShowing_IsFalse()
    {
        // Act - only 20 units of the top edge are on the monitor
        var onMonitor = WindowPlacement.IsOnAMonitor(new Rect(1900, 100, 1000, 600), _oneMonitor);

        // Assert
        await Assert.That(onMonitor).IsFalse();
    }

    [Test]
    public async Task IsOnAMonitor_PartlyOnSecondMonitor_IsTrue()
    {
        // Arrange
        Rect[] monitors = [new(0, 0, 1920, 1040), new(1920, 0, 1280, 1024)];

        // Act - straddles the two monitors
        var onMonitor = WindowPlacement.IsOnAMonitor(new Rect(1500, 100, 1000, 600), monitors);

        // Assert
        await Assert.That(onMonitor).IsTrue();
    }
}
