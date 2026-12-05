using System.Windows;
using ClipMate.Platform.ScreenCapture;
using Point = System.Windows.Point;

namespace ClipMate.Tests.Unit.Platform;

public class ScreenGeometryTests
{
    // A 4K monitor left of the main one, as Windows places it: negative coordinates
    private static readonly Int32Rect _leftMonitor = new(-3840, 0, 3840, 2160);

    [Test]
    public async Task FromFraction_SelectionOnAScaledOverlay_IsInThePicturesOwnPixels()
    {
        // Act: the middle quarter of the overlay, whatever size Windows drew it at
        var area = ScreenGeometry.FromFraction(_leftMonitor, new Rect(0.25, 0.25, 0.5, 0.5));

        // Assert
        await Assert.That(area).IsEqualTo(new Int32Rect(-3840 + 960, 540, 1920, 1080));
    }

    [Test]
    public async Task FromFraction_DragPastTheEdge_StaysOnTheMonitor()
    {
        // Act
        var area = ScreenGeometry.FromFraction(_leftMonitor, new Rect(0.9, -0.1, 0.5, 0.3));

        // Assert
        await Assert.That(area).IsEqualTo(new Int32Rect(-3840 + 3456, 0, 384, 432));
    }

    [Test]
    public async Task PointFromFraction_BottomRightCorner_IsTheLastPixel()
    {
        // Act
        var point = ScreenGeometry.PointFromFraction(_leftMonitor, new Point(1, 1));

        // Assert
        await Assert.That(point).IsEqualTo((-1, 2159));
    }

    [Test]
    public async Task Normalize_DragUpAndLeft_GivesTheSameRectangle()
    {
        // Act
        var area = ScreenGeometry.Normalize(new Point(300, 200), new Point(100, 50));

        // Assert
        await Assert.That(area).IsEqualTo(new Rect(100, 50, 200, 150));
    }

    [Test]
    public async Task RelativeTo_WindowHangingOffTheDesktop_IsCutToTheDesktop()
    {
        // Arrange: the desktop spans the left monitor and a 1920×1080 main monitor
        var desktop = new Int32Rect(-3840, 0, 5760, 2160);
        var window = new Int32Rect(1800, 1000, 400, 300);

        // Act
        var part = ScreenGeometry.RelativeTo(window, desktop);

        // Assert
        await Assert.That(part).IsEqualTo(new Int32Rect(5640, 1000, 120, 300));
    }

    [Test]
    public async Task RelativeTo_NoOverlap_IsNull()
    {
        // Act
        var part = ScreenGeometry.RelativeTo(new Int32Rect(5000, 0, 10, 10), new Int32Rect(0, 0, 1920, 1080));

        // Assert
        await Assert.That(part).IsNull();
    }

    [Test]
    public async Task ToFraction_WindowHangingOffTheMonitor_IsCutToTheMonitor()
    {
        // Arrange: a 3840×2160 monitor left of the main monitor, and a window that crosses onto the main monitor
        var monitor = new Int32Rect(-3840, 0, 3840, 2160);
        var window = new Int32Rect(-1920, 1080, 2400, 540);

        // Act
        var fraction = ScreenGeometry.ToFraction(monitor, window);

        // Assert
        await Assert.That(fraction).IsEqualTo(new Rect(0.5, 0.5, 0.5, 0.25));
    }

    [Test]
    public async Task ToFraction_WindowOnAnotherMonitor_IsNull()
    {
        // Act
        var fraction = ScreenGeometry.ToFraction(new Int32Rect(0, 0, 1920, 1080), new Int32Rect(2000, 0, 100, 100));

        // Assert
        await Assert.That(fraction).IsNull();
    }
}
