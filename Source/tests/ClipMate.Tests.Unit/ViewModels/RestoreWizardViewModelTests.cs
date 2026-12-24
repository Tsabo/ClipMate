using ClipMate.App.ViewModels;
using ClipMate.Core.Models.Configuration;

namespace ClipMate.Tests.Unit.ViewModels;

public class RestoreWizardViewModelTests
{
    private readonly RestoreWizardViewModel _viewModel = new(new DatabaseConfiguration { Name = "Work", FilePath = @"D:\Clips\work.db" });

    [Test]
    public async Task ReviewPage_OnlyFinishGoesOn()
    {
        // Next used to go to the last page, which said the restore had completed
        _viewModel.CurrentPage = 1;

        await Assert.That(_viewModel.CanGoNext).IsFalse();
        await Assert.That(_viewModel.ShowFinish).IsTrue();
        await Assert.That(_viewModel.CanGoBack).IsTrue();
    }

    [Test]
    public async Task SafetyCopyFolder_IsBesideTheDatabase() =>
        await Assert.That(_viewModel.SafetyCopyFolder).IsEqualTo(@"D:\Clips\Restore_Backup");
}
