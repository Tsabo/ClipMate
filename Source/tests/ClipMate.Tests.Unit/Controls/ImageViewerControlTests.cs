using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClipMate.App.Controls;
using ClipMate.Core.Models.Configuration;
using TUnit.Core.Executors;

namespace ClipMate.Tests.Unit.Controls;

/// <summary>
/// The Bitmap and Picture tabs show an image scaled, at actual size with scroll bars, or stretched, as ClipMate 7 does
/// (issue #75).
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class ImageViewerControlTests
{
    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Mode_EachMode_ShowsOnlyItsViewAndChecksItsItem()
    {
        // Arrange
        var viewer = new ImageViewerControl();

        foreach (var mode in Enum.GetValues<ImageViewMode>())
        {
            // Act
            viewer.Mode = mode;

            // Assert
            await Assert.That(viewer.ScaleView.Visibility == Visibility.Visible).IsEqualTo(mode == ImageViewMode.Scale);
            await Assert.That(viewer.ScrollView.Visibility == Visibility.Visible).IsEqualTo(mode == ImageViewMode.Scroll);
            await Assert.That(viewer.StretchView.Visibility == Visibility.Visible).IsEqualTo(mode == ImageViewMode.Stretch);
            await Assert.That(viewer.ScaleItem.IsChecked == true).IsEqualTo(mode == ImageViewMode.Scale);
            await Assert.That(viewer.ScrollItem.IsChecked == true).IsEqualTo(mode == ImageViewMode.Scroll);
            await Assert.That(viewer.StretchItem.IsChecked == true).IsEqualTo(mode == ImageViewMode.Stretch);
        }
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Mode_SetInCode_DoesNotRaiseModeChanged()
    {
        // Arrange: the clip viewer sets the saved mode as each clip loads, which is no choice of the user's
        var viewer = new ImageViewerControl();
        var raised = 0;
        viewer.ModeChanged += (_, _) => raised++;

        // Act
        viewer.Mode = ImageViewMode.Stretch;
        viewer.Mode = ImageViewMode.Scroll;

        // Assert
        await Assert.That(raised).IsEqualTo(0);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task RadioButton_Checked_SetsModeAndRaisesModeChanged()
    {
        // Arrange
        var viewer = new ImageViewerControl();
        var raised = 0;
        viewer.ModeChanged += (_, _) => raised++;

        // Act: the user picks Scroll
        viewer.ScrollItem.IsChecked = true;

        // Assert
        await Assert.That(viewer.Mode).IsEqualTo(ImageViewMode.Scroll);
        await Assert.That(raised).IsEqualTo(1);
        await Assert.That(viewer.ScrollView.Visibility).IsEqualTo(Visibility.Visible);
        await Assert.That(viewer.ScaleItem.IsChecked == true).IsFalse();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Source_Set_ShowsItInEveryViewWithItsSize()
    {
        // Arrange
        var viewer = new ImageViewerControl();
        var bitmap = BitmapOf(40, 30);

        // Act
        viewer.Source = bitmap;

        // Assert
        await Assert.That(viewer.ScaleView.Source).IsSameReferenceAs(bitmap);
        await Assert.That(viewer.ScrollImage.Source).IsSameReferenceAs(bitmap);
        await Assert.That(viewer.StretchView.Source).IsSameReferenceAs(bitmap);
        await Assert.That(viewer.DimensionsText.Text).IsEqualTo("40 × 30");
        await Assert.That(viewer.DimensionsBorder.Visibility).IsEqualTo(Visibility.Visible);
    }

    [Test]
    public async Task ActualSizeOf_ScaledScreen_TakesOneScreenPixelPerImagePixel()
    {
        // Arrange: a 300 × 150 image at 72 DPI, on a screen at 150%
        var bitmap = BitmapSource.Create(300, 150, 72, 72, PixelFormats.Bgra32, null, new byte[300 * 150 * 4], 300 * 4);

        // Act
        var size = ImageViewerControl.ActualSizeOf(bitmap, new DpiScale(1.5, 1.5));

        // Assert: 200 × 100 units at 1.5 pixels each, whatever DPI the image says it has
        await Assert.That(size.Width).IsEqualTo(200);
        await Assert.That(size.Height).IsEqualTo(100);
    }

    private static BitmapSource BitmapOf(int width, int height) =>
        BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, new byte[width * height * 4], width * 4);
}
