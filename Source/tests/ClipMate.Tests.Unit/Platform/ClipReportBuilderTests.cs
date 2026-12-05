using System.Globalization;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Platform.Services.Printing;

namespace ClipMate.Tests.Unit.Platform;

public class ClipReportBuilderTests
{
    private static readonly DateTime _printedAt = new(2026, 12, 5, 14, 30, 0);

    [Test]
    public async Task BuildAsync_NoClips_IsNull()
    {
        // Act
        var report = await ClipReportBuilder.BuildAsync([], new PrintConfiguration(), _printedAt, CultureInfo.InvariantCulture);

        // Assert
        await Assert.That(report).IsNull();
    }

    [Test]
    public async Task BuildAsync_TextAndALargePicture_PrintsTextInPortraitThenThePictureInLandscape()
    {
        // Arrange
        PrintClipData[] clips =
        [
            new() { ClipId = Guid.NewGuid(), Title = "Note", Content = "Hello" },
            new() { ClipId = Guid.NewGuid(), Title = "Screen", IsImage = true, ImageData = PrintClipSorterTests.Png(800, 600) },
        ];

        // Act
        using var report = await ClipReportBuilder.BuildAsync(clips, new PrintConfiguration(), _printedAt, CultureInfo.InvariantCulture);

        // Assert
        await Assert.That(report).IsNotNull();
        await Assert.That(report!.Pages.Count).IsEqualTo(2);
        await Assert.That(IsLandscape(report.Pages[0])).IsFalse();
        await Assert.That(IsLandscape(report.Pages[1])).IsTrue();
    }

    [Test]
    public async Task BuildAsync_SevenSmallPictures_PrintsSixToAPage()
    {
        // Arrange
        var clips = Enumerable.Range(0, 7)
            .Select(_ => new PrintClipData { ClipId = Guid.NewGuid(), IsImage = true, ImageData = PrintClipSorterTests.Png(40, 40) })
            .ToList();

        // Act
        using var report = await ClipReportBuilder.BuildAsync(clips, new PrintConfiguration(), _printedAt, CultureInfo.InvariantCulture);

        // Assert
        await Assert.That(report!.Pages.Count).IsEqualTo(2);
    }

    [Test]
    public async Task BuildAsync_OneClipPerPage_StartsEachTextClipOnANewPage()
    {
        // Arrange
        var configuration = new PrintConfiguration { TextReport = TextReportLayout.LandscapeOnePerPage };
        PrintClipData[] clips =
        [
            new() { ClipId = Guid.NewGuid(), Content = "One" },
            new() { ClipId = Guid.NewGuid(), Content = "Two" },
        ];

        // Act
        using var report = await ClipReportBuilder.BuildAsync(clips, configuration, _printedAt, CultureInfo.InvariantCulture);

        // Assert
        await Assert.That(report!.Pages.Count).IsEqualTo(2);
        await Assert.That(IsLandscape(report.Pages[0])).IsTrue();
    }

    private static bool IsLandscape(DevExpress.XtraPrinting.Page page) => page.PageSize.Width > page.PageSize.Height;
}
