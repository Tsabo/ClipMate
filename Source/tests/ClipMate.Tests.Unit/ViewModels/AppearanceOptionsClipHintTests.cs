using ClipMate.App.ViewModels;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using FakeItEasy;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClipMate.Tests.Unit.ViewModels;

/// <summary>
/// The "Show the start of a clip's text when hovering over it" option on the Appearance page.
/// </summary>
public class AppearanceOptionsClipHintTests
{
    private ClipMateConfiguration _configuration = null!;
    private AppearanceOptionsViewModel _viewModel = null!;

    [Before(Test)]
    public void Setup()
    {
        _configuration = new ClipMateConfiguration();
        var configurationService = A.Fake<IConfigurationService>();
        A.CallTo(() => configurationService.Configuration).Returns(_configuration);
        _viewModel = new AppearanceOptionsViewModel(configurationService, NullLogger<AppearanceOptionsViewModel>.Instance);
    }

    [Test]
    public async Task LoadAndSave_ShowClipHint_RoundTripsTheSetting()
    {
        // Arrange
        _configuration.Appearance.ShowClipHint = false;

        // Act
        _viewModel.LoadAsync();
        var loaded = _viewModel.ShowClipHint;
        _viewModel.ShowClipHint = true;
        _viewModel.SaveAsync();

        // Assert
        await Assert.That(loaded).IsFalse();
        await Assert.That(_configuration.Appearance.ShowClipHint).IsTrue();
    }

    [Test]
    public async Task ResetToDefaults_ShowClipHint_IsOn()
    {
        // Arrange
        _viewModel.ShowClipHint = false;

        // Act
        _viewModel.ResetToDefaultsCommand.Execute(null);

        // Assert
        await Assert.That(_viewModel.ShowClipHint).IsTrue();
    }
}
