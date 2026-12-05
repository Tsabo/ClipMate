using ClipMate.App.Services;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// When an Auto-Hide window hides as ClipMate loses focus: not while QuickPaste GoBack is on and not within 500 ms of
/// being shown (both ClipMate 7), and not while one of its dialogs is open.
/// </summary>
public class WindowVisibilityControllerTests
{
    private static readonly TimeSpan _longAgo = TimeSpan.FromMinutes(1);

    [Test]
    public async Task AutoHideSkipReason_NothingInTheWay_Hides()
    {
        // Act
        var reason = WindowVisibilityController.AutoHideSkipReason(false, _longAgo, false);

        // Assert
        await Assert.That(reason).IsNull();
    }

    [Test]
    public async Task AutoHideSkipReason_GoBackOn_StaysUp()
    {
        // Act
        var reason = WindowVisibilityController.AutoHideSkipReason(true, _longAgo, false);

        // Assert
        await Assert.That(reason).IsEqualTo("QuickPaste GoBack is on");
    }

    [Test]
    public async Task AutoHideSkipReason_JustShown_StaysUp()
    {
        // Act
        var reason = WindowVisibilityController.AutoHideSkipReason(false, TimeSpan.FromMilliseconds(499), false);

        // Assert
        await Assert.That(reason).IsEqualTo("shown 499 ms ago");
    }

    [Test]
    public async Task AutoHideSkipReason_ShownAtTheEndOfTheGracePeriod_Hides()
    {
        // Act
        var reason = WindowVisibilityController.AutoHideSkipReason(false, WindowVisibilityController.ShowGracePeriod, false);

        // Assert
        await Assert.That(reason).IsNull();
    }

    [Test]
    public async Task AutoHideSkipReason_DialogOpen_StaysUp()
    {
        // Act
        var reason = WindowVisibilityController.AutoHideSkipReason(false, _longAgo, true);

        // Assert
        await Assert.That(reason).IsEqualTo("one of its dialogs is open");
    }
}
