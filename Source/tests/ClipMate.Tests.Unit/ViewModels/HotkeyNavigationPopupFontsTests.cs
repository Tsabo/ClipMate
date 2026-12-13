using ClipMate.App.Helpers;
using ClipMate.App.ViewModels;
using ClipMate.Core.Models.Configuration;

namespace ClipMate.Tests.Unit.ViewModels;

/// <summary>
/// The hotkey navigation popup takes its fonts from the Fonts options tab.
/// </summary>
public class HotkeyNavigationPopupFontsTests
{
    [Test]
    public async Task From_NoFontsChosen_KeepsThePopupsOwnFonts()
    {
        // Act
        var fonts = HotkeyNavigationPopupFonts.From(new AppearanceConfiguration());

        // Assert
        await Assert.That(fonts).IsEqualTo(HotkeyNavigationPopupFonts.Default);
        await Assert.That(fonts.PreviewFontFamily.Source).IsEqualTo("Consolas");
    }

    [Test]
    public async Task From_ControlsFont_UsedForTitleCollectionAndPreview()
    {
        // Arrange - an empty ClipList font means the controls font
        var appearance = new AppearanceConfiguration { ControlsFontFamily = "Tahoma", ControlsFontSize = 14 };

        // Act
        var fonts = HotkeyNavigationPopupFonts.From(appearance);

        // Assert
        await Assert.That(fonts.TitleFontFamily.Source).IsEqualTo("Tahoma");
        await Assert.That(fonts.TitleFontSize).IsEqualTo(AppFonts.PointsToUnits(14));
        await Assert.That(fonts.PreviewFontFamily.Source).IsEqualTo("Tahoma");
        await Assert.That(fonts.PreviewFontSize).IsEqualTo(AppFonts.PointsToUnits(14));
    }

    [Test]
    public async Task From_ControlsFont_CollectionStaysSmallerThanTitle()
    {
        // Arrange
        var appearance = new AppearanceConfiguration { ControlsFontFamily = "Tahoma", ControlsFontSize = 16 };

        // Act
        var fonts = HotkeyNavigationPopupFonts.From(appearance);

        // Assert
        await Assert.That(fonts.CollectionFontSize).IsEqualTo(fonts.TitleFontSize * HotkeyNavigationPopupFonts.CollectionScale);
        await Assert.That(fonts.CollectionFontSize).IsLessThan(fonts.TitleFontSize);
    }

    [Test]
    public async Task From_ClipListFont_UsedForPreviewOnly()
    {
        // Arrange
        var appearance = new AppearanceConfiguration
        {
            ControlsFontFamily = "Tahoma", ControlsFontSize = 10, ClipListFontFamily = "Courier New", ClipListFontSize = 13,
        };

        // Act
        var fonts = HotkeyNavigationPopupFonts.From(appearance);

        // Assert
        await Assert.That(fonts.PreviewFontFamily.Source).IsEqualTo("Courier New");
        await Assert.That(fonts.PreviewFontSize).IsEqualTo(AppFonts.PointsToUnits(13));
        await Assert.That(fonts.TitleFontFamily.Source).IsEqualTo("Tahoma");
    }
}
