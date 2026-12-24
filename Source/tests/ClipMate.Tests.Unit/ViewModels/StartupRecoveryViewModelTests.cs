using ClipMate.App.ViewModels;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using FakeItEasy;
using Microsoft.Extensions.Logging.Abstractions;
using DialogResult = ClipMate.Core.Models.DialogResult;

namespace ClipMate.Tests.Unit.ViewModels;

public class StartupRecoveryViewModelTests
{
    private readonly ClipMateConfiguration _configuration = new()
    {
        DefaultDatabase = "work",
        Databases = new Dictionary<string, DatabaseConfiguration>
        {
            ["home"] = new() { Name = "Home" },
            ["work"] = new() { Name = "Work" },
        },
    };

    private readonly IConfigurationService _configurationService = A.Fake<IConfigurationService>();
    private readonly IDialogService _dialogService = A.Fake<IDialogService>();
    private readonly IDatabaseMaintenanceService _maintenanceService = A.Fake<IDatabaseMaintenanceService>();
    private readonly List<string> _restored = [];
    private int _backups;

    private StartupRecoveryViewModel Create(DialogResult answer = DialogResult.Yes)
    {
        A.CallTo(() => _configurationService.Configuration).Returns(_configuration);
        A.CallTo(() => _dialogService.ShowMessage(A<string>._, A<string>._, DialogButton.YesNo, A<DialogIcon>._)).Returns(answer);

        return new StartupRecoveryViewModel(_configurationService, _maintenanceService, _dialogService,
            () =>
            {
                _backups++;
                return Task.CompletedTask;
            },
            (key, _) => _restored.Add(key),
            NullLogger<StartupRecoveryViewModel>.Instance);
    }

    [Test]
    public async Task Opening_ChangesNothingAndSelectsTheDefaultDatabase()
    {
        var viewModel = Create();

        await Assert.That(viewModel.SelectedDatabase.Key).IsEqualTo("work");
        A.CallTo(_maintenanceService).MustNotHaveHappened();
        A.CallTo(() => _configurationService.SaveAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task ResetWindows_Confirmed_IsSavedForThisStart()
    {
        await Create().ResetWindowsCommand.ExecuteAsync(null);

        await Assert.That(_configuration.PendingSettingsReset).IsEqualTo(PendingSettingsReset.LayoutAndFonts);
        A.CallTo(() => _configurationService.SaveAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task NotConfirmed_ChangesNothing()
    {
        var viewModel = Create(DialogResult.No);

        await viewModel.ResetWindowsCommand.ExecuteAsync(null);
        await viewModel.RepairCommand.ExecuteAsync(null);

        await Assert.That(_configuration.PendingSettingsReset).IsEqualTo(PendingSettingsReset.None);
        A.CallTo(_maintenanceService).MustNotHaveHappened();
        A.CallTo(() => _configurationService.SaveAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task Repair_Confirmed_RepairsOnlyTheSelectedDatabase()
    {
        var viewModel = Create();
        viewModel.SelectedDatabase = viewModel.Databases.Single(p => p.Key == "home");

        await viewModel.RepairCommand.ExecuteAsync(null);

        A.CallTo(() => _maintenanceService.ComprehensiveRepairDatabaseAsync(_configuration.Databases["home"], A<IProgress<string>?>._, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
        A.CallTo(() => _maintenanceService.ComprehensiveRepairDatabaseAsync(_configuration.Databases["work"], A<IProgress<string>?>._, A<CancellationToken>._))
            .MustNotHaveHappened();
        await Assert.That(viewModel.Status).Contains("Home");
        await Assert.That(viewModel.IsReady).IsTrue();
    }

    [Test]
    public async Task Repair_Fails_TellsTheUserAndLeavesTheWindowUsable()
    {
        A.CallTo(() => _maintenanceService.ComprehensiveRepairDatabaseAsync(A<DatabaseConfiguration>._, A<IProgress<string>?>._, A<CancellationToken>._))
            .Throws(new InvalidDataException("too damaged"));
        var viewModel = Create();

        await viewModel.RepairCommand.ExecuteAsync(null);

        A.CallTo(() => _dialogService.ShowMessage(A<string>.That.Contains("too damaged"), A<string>._, DialogButton.OK, DialogIcon.Error))
            .MustHaveHappenedOnceExactly();
        await Assert.That(viewModel.IsReady).IsTrue();
        await Assert.That(viewModel.Status).IsEmpty();
    }

    [Test]
    public async Task ReadOnlyDatabase_IsNotRepairedOrRestored()
    {
        _configuration.Databases["work"].ReadOnly = true;
        var viewModel = Create();

        await viewModel.RepairCommand.ExecuteAsync(null);
        await viewModel.RestoreCommand.ExecuteAsync(null);

        A.CallTo(_maintenanceService).MustNotHaveHappened();
        await Assert.That(_restored).IsEmpty();
    }

    [Test]
    public async Task BackUpAndRestore_OpenTheirWindows()
    {
        var viewModel = Create();

        await viewModel.BackUpCommand.ExecuteAsync(null);
        await viewModel.RestoreCommand.ExecuteAsync(null);

        await Assert.That(_backups).IsEqualTo(1);
        await Assert.That(_restored).IsEquivalentTo(["work"]);
    }
}
