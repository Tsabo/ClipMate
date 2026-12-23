using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClipMate.App.Controls;
using ClipMate.App.ViewModels;
using ClipMate.Core.Models.Configuration;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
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
    [TestExecutor<STAThreadExecutor>]
    public async Task TackItem_Checked_TacksTheViewer()
    {
        // Arrange
        var viewer = new ImageViewerControl();

        // Act: the user presses Tack, then presses it again
        viewer.TackItem.IsChecked = true;
        var tackedAfterPress = viewer.IsTacked;
        viewer.TackItem.IsChecked = false;

        // Assert
        await Assert.That(tackedAfterPress).IsTrue();
        await Assert.That(viewer.IsTacked).IsFalse();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task IsTacked_SharedWithTheTextTab_ShowsInEveryViewer()
    {
        // Arrange: the Bitmap and Picture tabs bind to the Text tab toolbar's Tack, as the clip viewer does
        var toolbar = new ClipViewerToolbarViewModel(new StrongReferenceMessenger(), NullLogger<ClipViewerToolbarViewModel>.Instance);
        var bitmapViewer = ViewerTackedTo(toolbar);
        var pictureViewer = ViewerTackedTo(toolbar);

        // Act: the user tacks from the Bitmap tab
        bitmapViewer.TackItem.IsChecked = true;

        // Assert
        await Assert.That(toolbar.IsTacked).IsTrue();
        await Assert.That(pictureViewer.TackItem.IsChecked == true).IsTrue();

        // Act: and untacks from the Text tab
        toolbar.ToggleTackCommand.Execute(null);

        // Assert
        await Assert.That(bitmapViewer.TackItem.IsChecked == true).IsFalse();
        await Assert.That(pictureViewer.IsTacked).IsFalse();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task ViewMenu_Opened_ChecksTheTackAndTheMode()
    {
        // Arrange
        var viewer = new ImageViewerControl { IsTacked = true, Mode = ImageViewMode.Stretch };

        // Act
        viewer.ViewMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent, viewer.ViewMenu));

        // Assert
        await Assert.That(viewer.TackMenuItem.IsChecked).IsTrue();
        await Assert.That(viewer.ScaleMenuItem.IsChecked).IsFalse();
        await Assert.That(viewer.ScrollMenuItem.IsChecked).IsFalse();
        await Assert.That(viewer.StretchMenuItem.IsChecked).IsTrue();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task ViewMenu_ItemsClicked_SetTackAndModeAndRaiseModeChanged()
    {
        // Arrange
        var viewer = new ImageViewerControl();
        var raised = 0;
        viewer.ModeChanged += (_, _) => raised++;

        // Act: the user picks Tack To Clip, then Scroll, from the right-click menu
        viewer.TackMenuItem.IsChecked = true;
        viewer.TackMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, viewer.TackMenuItem));
        viewer.ScrollMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, viewer.ScrollMenuItem));

        // Assert
        await Assert.That(viewer.IsTacked).IsTrue();
        await Assert.That(viewer.TackItem.IsChecked == true).IsTrue();
        await Assert.That(viewer.Mode).IsEqualTo(ImageViewMode.Scroll);
        await Assert.That(viewer.ScrollItem.IsChecked == true).IsTrue();
        await Assert.That(raised).IsEqualTo(1);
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

    private static ImageViewerControl ViewerTackedTo(ClipViewerToolbarViewModel toolbar)
    {
        var viewer = new ImageViewerControl();
        viewer.SetBinding(ImageViewerControl.IsTackedProperty,
            new Binding(nameof(ClipViewerToolbarViewModel.IsTacked)) { Source = toolbar, Mode = BindingMode.TwoWay });

        return viewer;
    }

    private static BitmapSource BitmapOf(int width, int height) =>
        BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, new byte[width * height * 4], width * 4);
}
