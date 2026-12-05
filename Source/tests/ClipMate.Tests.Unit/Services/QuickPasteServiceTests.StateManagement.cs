using ClipMate.Core.Models.Configuration;
using FakeItEasy;

namespace ClipMate.Tests.Unit.Services;

public partial class QuickPasteServiceTests
{
    [Test]
    public async Task GetGoBackState_ReturnsTrue_Initially()
    {
        // Arrange
        var service = CreateService();

        // Act & Assert - Default value is false
        await Assert.That(service.GetGoBackState()).IsFalse();
    }

    [Test]
    public async Task SetGoBackState_UpdatesState()
    {
        // Arrange
        var service = CreateService();

        // Act
        service.SetGoBackState(false);

        // Assert
        await Assert.That(service.GetGoBackState()).IsFalse();
    }

    [Test]
    public async Task SetGoBackState_CanBeToggledOn()
    {
        // Arrange
        var service = CreateService();
        service.SetGoBackState(false);

        // Act
        service.SetGoBackState(true);

        // Assert
        await Assert.That(service.GetGoBackState()).IsTrue();
    }

    [Test]
    public async Task GetGoBackState_ReadsTheSavedSetting()
    {
        // Arrange
        var service = CreateService();
        _testConfiguration.Preferences.QuickPasteGoBack = true;

        // Act & Assert
        await Assert.That(service.GetGoBackState()).IsTrue();
    }

    [Test]
    public async Task SetGoBackState_SavesTheSetting()
    {
        // Arrange - ClipMate 7 saves QPGoBack, so GoBack is still on after a restart
        var service = CreateService();

        // Act
        service.SetGoBackState(true);

        // Assert
        await Assert.That(_testConfiguration.Preferences.QuickPasteGoBack).IsTrue();
        A.CallTo(() => _mockConfigurationService.SaveAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetSelectedFormattingString_ReturnsDefaultFormattingString()
    {
        // Arrange
        var service = CreateService();

        // Act
        var format = service.GetSelectedFormattingString();

        // Assert
        await Assert.That(format).IsNotNull();
        await Assert.That(format!.TitleTrigger).IsEqualTo("*");
        await Assert.That(format.Title).IsEqualTo("Default - Ctrl+V");
    }

    [Test]
    public async Task SelectFormattingString_UpdatesSelectedFormat()
    {
        // Arrange
        var service = CreateService();
        var newFormat = new QuickPasteFormattingString
        {
            Title = "Custom Format",
            Preamble = "Test",
            PasteKeystrokes = "^v",
            Postamble = "",
            TitleTrigger = "",
        };

        // Act
        service.SelectFormattingString(newFormat);

        // Assert
        var selected = service.GetSelectedFormattingString();
        await Assert.That(selected).IsEqualTo(newFormat);
        await Assert.That(selected!.Title).IsEqualTo("Custom Format");
    }

    [Test]
    public async Task SelectFormattingString_CanSetToNull()
    {
        // Arrange
        var service = CreateService();

        // Act
        service.SelectFormattingString(null);

        // Assert
        await Assert.That(service.GetSelectedFormattingString()).IsNull();
    }
}
