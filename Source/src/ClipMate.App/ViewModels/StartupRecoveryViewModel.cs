using ClipMate.App.Services;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using DialogResult = ClipMate.Core.Models.DialogResult;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for the window shown when Shift is held while ClipMate starts, before any database is opened (ClipMate 7's
/// Start / Recovery menu). Nothing is changed until the user picks it and confirms.
/// </summary>
public partial class StartupRecoveryViewModel : ObservableObject
{
    private const string _repairTitle = "Repair Database";
    private const string _resetTitle = "Reset Windows and Toolbars";
    private const string _restoreTitle = "Restore Database";

    private readonly Func<Task> _backUp;
    private readonly IConfigurationService _configurationService;
    private readonly IDialogService _dialogService;
    private readonly ILogger<StartupRecoveryViewModel> _logger;
    private readonly IDatabaseMaintenanceService _maintenanceService;
    private readonly Action<string, DatabaseConfiguration> _restore;

    /// <summary>
    /// Whether a repair or backup is running, during which the window stays open.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    private bool _isBusy;

    /// <summary>
    /// The database to repair or restore, by its key in the settings.
    /// </summary>
    [ObservableProperty]
    private KeyValuePair<string, DatabaseConfiguration> _selectedDatabase;

    /// <summary>
    /// What is being done, or was done last.
    /// </summary>
    [ObservableProperty]
    private string _status = string.Empty;

    /// <summary>
    /// Initializes a new instance of the <see cref="StartupRecoveryViewModel" /> class.
    /// </summary>
    /// <param name="configurationService">The loaded settings.</param>
    /// <param name="maintenanceService">Checks and repairs the databases.</param>
    /// <param name="dialogService">Asks and tells the user.</param>
    /// <param name="backUp">Shows the backup window for every database.</param>
    /// <param name="restore">Shows the restore wizard for one database.</param>
    /// <param name="logger">The logger.</param>
    public StartupRecoveryViewModel(IConfigurationService configurationService,
        IDatabaseMaintenanceService maintenanceService,
        IDialogService dialogService,
        Func<Task> backUp,
        Action<string, DatabaseConfiguration> restore,
        ILogger<StartupRecoveryViewModel> logger)
    {
        _configurationService = configurationService;
        _maintenanceService = maintenanceService;
        _dialogService = dialogService;
        _backUp = backUp;
        _restore = restore;
        _logger = logger;

        var configuration = configurationService.Configuration;
        Databases = [.. configuration.Databases];
        _selectedDatabase = Databases.FirstOrDefault(p => p.Key == configuration.DefaultDatabase, Databases[0]);
    }

    /// <summary>
    /// The databases in the settings.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, DatabaseConfiguration>> Databases { get; }

    /// <summary>
    /// Whether nothing is running.
    /// </summary>
    public bool IsReady => !IsBusy;

    [RelayCommand]
    private Task ResetWindowsAsync() =>
        RunAsync(_resetTitle, async () =>
        {
            if (!Confirm("This will put ClipMate's windows and toolbars back to their default size, position and buttons, and the editor font back to its default.\n\nContinue?", _resetTitle))
                return;

            SettingsReset.Request(_configurationService.Configuration, PendingSettingsReset.LayoutAndFonts);
            await _configurationService.SaveAsync();
            Status = "Windows and toolbars will be reset when ClipMate starts.";
        });

    [RelayCommand]
    private Task RepairAsync() =>
        RunAsync(_repairTitle, async () =>
        {
            var database = SelectedDatabase.Value;
            if (!CanChange(database, _repairTitle) || !Confirm(DatabaseMaintenanceCoordinator.ComprehensiveRepairQuestion(database.Name), _repairTitle))
                return;

            var progress = new Progress<string>(p =>
            {
                if (IsBusy)
                    Status = p;
            });

            // Compacting blocks the thread it runs on
            await Task.Run(() => _maintenanceService.ComprehensiveRepairDatabaseAsync(database, progress));
            await _configurationService.SaveAsync(); // The repair compacted the database: remember when
            IsBusy = false;
            Status = $"'{database.Name}' has been repaired.";
        });

    [RelayCommand]
    private Task BackUpAsync() => RunAsync("Back Up Databases", _backUp);

    [RelayCommand]
    private Task RestoreAsync() =>
        RunAsync(_restoreTitle, () =>
        {
            if (CanChange(SelectedDatabase.Value, _restoreTitle))
                _restore(SelectedDatabase.Key, SelectedDatabase.Value);

            return Task.CompletedTask;
        });

    private async Task RunAsync(string step, Func<Task> action)
    {
        Status = string.Empty;
        IsBusy = true;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "{Step} failed at startup", step);
            IsBusy = false;
            Status = string.Empty;
            _dialogService.ShowMessage($"This could not be finished.\n\n{ex.Message}", step, DialogButton.OK, DialogIcon.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool Confirm(string question, string title) =>
        _dialogService.ShowMessage(question, title, DialogButton.YesNo, DialogIcon.Warning) == DialogResult.Yes;

    private bool CanChange(DatabaseConfiguration database, string title)
    {
        if (!database.ReadOnly)
            return true;

        _dialogService.ShowMessage($"The database '{database.Name}' is read-only. Start ClipMate and turn off Read Only in its properties first.", title);
        return false;
    }
}
