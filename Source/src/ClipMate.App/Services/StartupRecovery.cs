using ClipMate.App.Helpers;
using ClipMate.App.ViewModels;
using ClipMate.App.Views.Dialogs;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data.Services;
using ClipMate.Platform.Helpers;
using Microsoft.Extensions.Logging;
using Application = System.Windows.Application;

namespace ClipMate.App.Services;

/// <summary>
/// Opens the startup recovery window when Shift is held while ClipMate starts, as in ClipMate 7.
/// </summary>
public static class StartupRecovery
{
    /// <summary>
    /// The command-line switch that opens the window without holding Shift.
    /// </summary>
    public const string Switch = "--recovery";

    /// <summary>
    /// Whether the user asked for the window. Read it as early as possible, while Shift is still held.
    /// </summary>
    public static bool IsRequested(IReadOnlyList<string> args) =>
        args.Any(p => p.Equals(Switch, StringComparison.OrdinalIgnoreCase)) || ShiftKey.IsDown;

    /// <summary>
    /// Shows the window. Call it before any database is opened.
    /// </summary>
    /// <returns>Whether to go on starting ClipMate.</returns>
    public static bool Show(IConfigurationService configurationService, ILoggerFactory loggerFactory)
    {
        var maintenanceService = new DatabaseMaintenanceService(loggerFactory.CreateLogger<DatabaseMaintenanceService>());
        var backups = new BackupOrchestrationService(configurationService, maintenanceService, loggerFactory.CreateLogger<BackupOrchestrationService>());

        var viewModel = new StartupRecoveryViewModel(configurationService,
            maintenanceService,
            new DialogService(),
            () => backups.CheckAndPromptForBackupsAsync(true),
            (key, database) =>
            {
                var wizard = new DatabaseRestoreWizard(key, database, maintenanceService, null, loggerFactory.CreateLogger<DatabaseRestoreWizard>());
                wizard.CenterOnOwnerOrScreen(Application.Current.Windows.OfType<StartupRecoveryDialog>().FirstOrDefault());
                wizard.ShowDialog();
            },
            loggerFactory.CreateLogger<StartupRecoveryViewModel>());

        return new StartupRecoveryDialog(viewModel).ShowDialog() == true;
    }
}
