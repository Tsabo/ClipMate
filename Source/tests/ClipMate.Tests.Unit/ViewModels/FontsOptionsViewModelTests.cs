using ClipMate.App.ViewModels;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using FakeItEasy;

namespace ClipMate.Tests.Unit.ViewModels;

/// <summary>
/// The Fonts options tab: the ClipList font and the font of every other control.
/// </summary>
public class FontsOptionsViewModelTests
{
    private ClipMateConfiguration _configuration = null!;
    private FontsOptionsViewModel _viewModel = null!;

    [Before(Test)]
    public void Setup()
    {
        _configuration = new ClipMateConfiguration();
        var configurationService = A.Fake<IConfigurationService>();
        A.CallTo(() => configurationService.Configuration).Returns(_configuration);
        _viewModel = new FontsOptionsViewModel(configurationService, ["Arial", "Consolas"]);
    }

    [Test]
    public async Task Load_NoFontsChosen_LeavesBothOff()
    {
        // Act
        _viewModel.LoadAsync();

        // Assert
        await Assert.That(_viewModel.UseClipListFont).IsFalse();
        await Assert.That(_viewModel.UseControlsFont).IsFalse();
        await Assert.That(_viewModel.ClipListFontSize).IsEqualTo(FontsOptionsViewModel.DefaultSize);
        await Assert.That(_viewModel.AvailableFonts).Contains("Consolas");
    }

    [Test]
    public async Task LoadAndSave_ChosenFonts_RoundTrip()
    {
        // Arrange
        _configuration.Appearance.ClipListFontFamily = "Consolas";
        _configuration.Appearance.ClipListFontSize = 11;

        // Act
        _viewModel.LoadAsync();
        var loadedClipList = (_viewModel.UseClipListFont, _viewModel.ClipListFontFamily, _viewModel.ClipListFontSize);
        _viewModel.UseControlsFont = true;
        _viewModel.ControlsFontFamily = "Arial";
        _viewModel.ControlsFontSize = 10;
        _viewModel.SaveAsync();

        // Assert
        await Assert.That(loadedClipList).IsEqualTo((true, "Consolas", 11.0));
        await Assert.That(_configuration.Appearance.ClipListFontFamily).IsEqualTo("Consolas");
        await Assert.That(_configuration.Appearance.ControlsFontFamily).IsEqualTo("Arial");
        await Assert.That(_configuration.Appearance.ControlsFontSize).IsEqualTo(10.0);
    }

    [Test]
    public async Task Save_FontTurnedOff_GoesBackToTheDefault()
    {
        // Arrange
        _configuration.Appearance.ControlsFontFamily = "Arial";
        _viewModel.LoadAsync();

        // Act
        _viewModel.UseControlsFont = false;
        _viewModel.SaveAsync();

        // Assert
        await Assert.That(_configuration.Appearance.ControlsFontFamily).IsEmpty();
    }
}
