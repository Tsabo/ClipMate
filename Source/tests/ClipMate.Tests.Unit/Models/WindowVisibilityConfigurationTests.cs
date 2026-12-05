using ClipMate.Core.Models.Configuration;

namespace ClipMate.Tests.Unit.Models;

/// <summary>
/// Each window's View > Visibility settings, with ClipMate 7's defaults (<c>visRotate</c> 0 for every window,
/// <c>BVisRotate</c> 3 for the ClipBar's Classic) and its transparency rule (only an Always On Top window, only below
/// alpha 240).
/// </summary>
public class WindowVisibilityConfigurationTests
{
    [Test]
    public async Task Defaults_MatchClipMate7()
    {
        // Act
        var preferences = new PreferencesConfiguration();

        // Assert
        await Assert.That(preferences.ClassicVisibility.Mode).IsEqualTo(WindowVisibility.Normal);
        await Assert.That(preferences.ClassicHotkeyVisibility.Mode).IsEqualTo(WindowVisibility.AutoHide);
        await Assert.That(preferences.ExplorerVisibility.Mode).IsEqualTo(WindowVisibility.Normal);
        await Assert.That(preferences.ClipViewerVisibility.Mode).IsEqualTo(WindowVisibility.Normal);
        await Assert.That(preferences.ClassicVisibility.Alpha).IsEqualTo(WindowVisibilityConfiguration.OpaqueAlpha);
        await Assert.That(preferences.QuickPasteGoBack).IsFalse();
    }

    [Test]
    [Arguments(WindowVisibility.Normal)]
    [Arguments(WindowVisibility.AutoHide)]
    public async Task UnfocusedAlpha_NotAlwaysOnTop_StaysOpaque(WindowVisibility mode)
    {
        // Arrange
        var settings = new WindowVisibilityConfiguration { Mode = mode, Alpha = 100 };

        // Act & Assert
        await Assert.That(settings.UnfocusedAlpha).IsNull();
    }

    [Test]
    [Arguments(100, 100)]
    [Arguments(239, 239)]
    [Arguments(10, WindowVisibilityConfiguration.MinimumAlpha)]
    public async Task UnfocusedAlpha_AlwaysOnTopBelow240_IsTheAlpha(int alpha, int expected)
    {
        // Arrange
        var settings = new WindowVisibilityConfiguration { Mode = WindowVisibility.AlwaysOnTop, Alpha = alpha };

        // Act & Assert
        await Assert.That(settings.UnfocusedAlpha).IsEqualTo(expected);
    }

    [Test]
    [Arguments(240)]
    [Arguments(255)]
    public async Task UnfocusedAlpha_AlwaysOnTopAt240OrAbove_StaysOpaque(int alpha)
    {
        // Arrange
        var settings = new WindowVisibilityConfiguration { Mode = WindowVisibility.AlwaysOnTop, Alpha = alpha };

        // Act & Assert
        await Assert.That(settings.UnfocusedAlpha).IsNull();
    }
}
