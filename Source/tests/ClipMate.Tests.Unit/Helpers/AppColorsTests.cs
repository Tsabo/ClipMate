using System.Windows;
using System.Windows.Media;
using ClipMate.App.Helpers;
using ClipMate.Core.Models.Configuration;
using TUnit.Core.Executors;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// Read-only collections and warnings are red, in a lighter red in the dark theme so that they stay readable.
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class AppColorsTests
{
    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Apply_LightTheme_ReadOnlyCollectionsAreMaroonAsInClipMate7()
    {
        // Arrange
        var resources = new ResourceDictionary();

        // Act
        AppColors.Apply(resources, AppTheme.Light);

        // Assert
        await Assert.That(ColorOf(resources, AppColors.ReadOnlyCollectionForegroundKey)).IsEqualTo(Colors.Maroon);
        await Assert.That(ColorOf(resources, AppColors.WarningForegroundKey)).IsEqualTo(Colors.Red);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    [Arguments(AppColors.ReadOnlyCollectionForegroundKey)]
    [Arguments(AppColors.WarningForegroundKey)]
    public async Task Apply_DarkTheme_UsesALightRed(string key)
    {
        // Arrange
        var resources = new ResourceDictionary();

        // Act
        AppColors.Apply(resources, AppTheme.Dark);

        // Assert
        var color = ColorOf(resources, key);
        await Assert.That(color.R).IsGreaterThan((byte)0xE0);
        await Assert.That(color.G).IsGreaterThan((byte)0x70);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Apply_SwitchingTheme_ReplacesTheColors()
    {
        // Arrange
        var resources = new ResourceDictionary();
        AppColors.Apply(resources, AppTheme.Dark);

        // Act
        AppColors.Apply(resources, AppTheme.Light);

        // Assert
        await Assert.That(ColorOf(resources, AppColors.ReadOnlyCollectionForegroundKey)).IsEqualTo(Colors.Maroon);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    [Arguments(AppColors.PanelBackgroundKey)]
    [Arguments(AppColors.ReadOnlyFieldBackgroundKey)]
    [Arguments(AppColors.ListBackgroundKey)]
    public async Task Apply_DarkTheme_BackgroundsAreDark(string key)
    {
        // Arrange - the dark theme's text is light, so a light background would hide it
        var resources = new ResourceDictionary();

        // Act
        AppColors.Apply(resources, AppTheme.Dark);

        // Assert
        await Assert.That(Brightness(ColorOf(resources, key))).IsLessThan(0x40);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    [Arguments(AppColors.PanelBackgroundKey)]
    [Arguments(AppColors.ReadOnlyFieldBackgroundKey)]
    [Arguments(AppColors.ListBackgroundKey)]
    public async Task Apply_LightTheme_BackgroundsAreLight(string key)
    {
        // Arrange
        var resources = new ResourceDictionary();

        // Act
        AppColors.Apply(resources, AppTheme.Light);

        // Assert
        await Assert.That(Brightness(ColorOf(resources, key))).IsGreaterThan(0xD0);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    [Arguments(AppColors.AccentForegroundKey)]
    [Arguments(AppColors.LinkForegroundKey)]
    public async Task Apply_DarkTheme_BluesAreLighterThanInTheLightTheme(string key)
    {
        // Arrange
        var dark = new ResourceDictionary();
        var light = new ResourceDictionary();

        // Act
        AppColors.Apply(dark, AppTheme.Dark);
        AppColors.Apply(light, AppTheme.Light);

        // Assert
        await Assert.That(Brightness(ColorOf(dark, key))).IsGreaterThan(Brightness(ColorOf(light, key)));
    }

    private static int Brightness(Color color) => (color.R * 299 + color.G * 587 + color.B * 114) / 1000;

    private static Color ColorOf(ResourceDictionary resources, string key) => ((SolidColorBrush)resources[key]).Color;
}
