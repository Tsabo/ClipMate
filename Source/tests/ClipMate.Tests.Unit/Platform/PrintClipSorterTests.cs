using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClipMate.Core.Models;
using ClipMate.Platform.Services.Printing;

namespace ClipMate.Tests.Unit.Platform;

public class PrintClipSorterTests
{
    [Test]
    [Arguments(639, 639, false)]
    [Arguments(640, 10, true)]
    [Arguments(10, 640, true)]
    [Arguments(1920, 1080, true)]
    public async Task IsLarge_AtLeastTheThresholdOnEitherSide_IsLarge(int width, int height, bool expected)
    {
        // Act & Assert
        await Assert.That(PrintClipSorter.IsLarge(new PictureSize(width, height), 640)).IsEqualTo(expected);
    }

    [Test]
    public async Task IsLarge_ThresholdZero_MakesEveryPictureLarge()
    {
        // Act & Assert
        await Assert.That(PrintClipSorter.IsLarge(new PictureSize(1, 1), 0)).IsTrue();
    }

    [Test]
    public async Task Sort_SplitsTextLargeAndSmallKeepingTheirOrder()
    {
        // Arrange
        var text1 = Text("one");
        var small = Picture(1);
        var large = Picture(2);
        var text2 = Text("two");
        var sizes = new Dictionary<byte, PictureSize> { [1] = new(100, 100), [2] = new(800, 600) };

        // Act
        var sorted = PrintClipSorter.Sort([text1, small, large, text2], 640, data => sizes[data[0]]);

        // Assert
        await Assert.That(sorted.Text).IsEquivalentTo(new[] { text1, text2 });
        await Assert.That(sorted.SmallPictures).IsEquivalentTo(new[] { small });
        await Assert.That(sorted.LargePictures).IsEquivalentTo(new[] { large });
    }

    [Test]
    public async Task Sort_PictureThatCannotBeRead_IsLarge()
    {
        // Arrange
        var picture = Picture(1);

        // Act
        var sorted = PrintClipSorter.Sort([picture], 640, _ => null);

        // Assert
        await Assert.That(sorted.LargePictures).IsEquivalentTo(new[] { picture });
        await Assert.That(sorted.SmallPictures).IsEmpty();
    }

    [Test]
    public async Task Measure_Png_ReadsItsPixelSize()
    {
        // Act
        var size = PrintClipSorter.Measure(Png(30, 20));

        // Assert
        await Assert.That(size).IsEqualTo(new PictureSize(30, 20));
    }

    [Test]
    public async Task Measure_NotAPicture_IsNull()
    {
        // Act & Assert
        await Assert.That(PrintClipSorter.Measure([1, 2, 3])).IsNull();
    }

    internal static byte[] Png(int width, int height)
    {
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, new byte[width * height], width);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);

        return stream.ToArray();
    }

    private static PrintClipData Text(string content) => new() { ClipId = Guid.NewGuid(), Content = content };

    private static PrintClipData Picture(byte marker) => new() { ClipId = Guid.NewGuid(), IsImage = true, ImageData = [marker] };
}
