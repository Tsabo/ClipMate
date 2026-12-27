using ClipMate.App.ViewModels;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Platform;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClipMate.Tests.Unit.ViewModels;

public class GeneralOptionsDefaultsTests
{
    [Test]
    public async Task ResetToDefaults_LoadExplorerAtStartup_IsAsInANewInstallation()
    {
        // Arrange
        var viewModel = new GeneralOptionsViewModel(A.Fake<IConfigurationService>(), A.Fake<IStartupManager>(), A.Fake<IMessenger>(),
            NullLogger<GeneralOptionsViewModel>.Instance)
        {
            LoadExplorerAtStartup = false,
        };

        // Act
        viewModel.ResetToDefaultsCommand.Execute(null);

        // Assert
        await Assert.That(viewModel.LoadExplorerAtStartup).IsEqualTo(new PreferencesConfiguration().LoadExplorerAtStartup);
    }
}
