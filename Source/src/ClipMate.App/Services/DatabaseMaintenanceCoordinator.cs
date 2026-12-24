using ClipMate.App.Helpers;
using ClipMate.App.Views.Dialogs;
using ClipMate.Core.Events;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data.Services;
using CommunityToolkit.Mvvm.Messaging;
using DevExpress.Xpf.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Application = System.Windows.Application;

namespace ClipMate.App.Services;

/// <summary>
/// Coordinates database maintenance operations by handling database-related events
/// and invoking the appropriate dialogs/services regardless of which window is active.
/// </summary>
public class DatabaseMaintenanceCoordinator :
    IRecipient<BackupDatabaseRequestedEvent>,
    IRecipient<RestoreDatabaseRequestedEvent>,
    IRecipient<EmptyTrashRequestedEvent>,
    IRecipient<SimpleRepairRequestedEvent>,
    IRecipient<ComprehensiveRepairRequestedEvent>,
    IRecipient<RunCleanupNowRequestedEvent>
{
    private readonly IConfigurationService _configurationService;
    private readonly IDatabaseManager _databaseManager;
    private readonly ILogger<DatabaseMaintenanceCoordinator> _logger;
    private readonly IDatabaseMaintenanceService _maintenanceService;
    private readonly IMessenger _messenger;
    private readonly IServiceProvider _serviceProvider;

    public DatabaseMaintenanceCoordinator(IServiceProvider serviceProvider,
        IDatabaseMaintenanceService maintenanceService,
        IDatabaseManager databaseManager,
        IConfigurationService configurationService,
        IMessenger messenger,
        ILogger<DatabaseMaintenanceCoordinator> logger)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _maintenanceService = maintenanceService ?? throw new ArgumentNullException(nameof(maintenanceService));
        _databaseManager = databaseManager ?? throw new ArgumentNullException(nameof(databaseManager));
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Register for all database maintenance events
        _messenger.Register<BackupDatabaseRequestedEvent>(this);
        _messenger.Register<RestoreDatabaseRequestedEvent>(this);
        _messenger.Register<EmptyTrashRequestedEvent>(this);
        _messenger.Register<SimpleRepairRequestedEvent>(this);
        _messenger.Register<ComprehensiveRepairRequestedEvent>(this);
        _messenger.Register<RunCleanupNowRequestedEvent>(this);

        _logger.LogInformation("DatabaseMaintenanceCoordinator initialized and registered for events");
    }

    /// <summary>
    /// Handles BackupDatabaseRequestedEvent from menu.
    /// </summary>
    public void Receive(BackupDatabaseRequestedEvent message)
    {
        Application.Current.Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                var loadedDatabases = _databaseManager.GetLoadedDatabases().ToList();

                if (loadedDatabases.Count == 0)
                {
                    ThemedMessageBox.Show("No database is currently loaded.", "Backup Database", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var globalBackupInterval = _configurationService.Configuration.Preferences.BackupIntervalDays;
                var globalAutoConfirm = _configurationService.Configuration.Preferences.AutoConfirmBackupSeconds;

                if (loadedDatabases.Count == 1)
                {
                    // Single database - show simple backup dialog
                    var currentDb = loadedDatabases[0];
                    var dialog = new DatabaseBackupDialog(currentDb, globalBackupInterval, globalAutoConfirm)
                    {
                        Owner = Application.Current.GetDialogOwner(),
                    };

                    _logger.LogInformation("Showing backup dialog for database: {Name}", currentDb.Name);

                    var confirmed = dialog.ShowDialog() == true;
                    await SaveAutoConfirmBackupSecondsAsync(dialog.AutoConfirmSeconds);

                    if (confirmed && dialog is { ShouldBackup: true, UpdatedConfiguration: not null })
                    {
                        // Perform the backup
                        var backupPath = await _maintenanceService.BackupDatabaseAsync(
                            currentDb,
                            dialog.UpdatedConfiguration.BackupDirectory);

                        // Update configuration
                        currentDb.LastBackupDate = DateTime.Now;
                        currentDb.BackupDirectory = dialog.UpdatedConfiguration.BackupDirectory;

                        await _configurationService.SaveAsync();

                        _logger.LogInformation("Backup completed: {Path}", backupPath);
                        ThemedMessageBox.Show($"Database backup completed successfully!\n\nBackup saved to:\n{backupPath}",
                            "Backup Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                else
                {
                    // Multiple databases - show batch backup dialog
                    var dialog = new MultipleDatabaseBackupDialog(
                        loadedDatabases,
                        globalBackupInterval,
                        globalAutoConfirm)
                    {
                        Owner = Application.Current.GetDialogOwner(),
                    };

                    _logger.LogInformation("Showing multiple database backup dialog for {Count} databases", loadedDatabases.Count);

                    var confirmed = dialog.ShowDialog() == true;
                    await SaveAutoConfirmBackupSecondsAsync(dialog.AutoConfirmSeconds);

                    if (confirmed && dialog.ShouldBackup && dialog.SelectedDatabases.Count != 0)
                    {
                        foreach (var item in dialog.SelectedDatabases)
                        {
                            try
                            {
                                var backupPath = await _maintenanceService.BackupDatabaseAsync(
                                    item,
                                    item.BackupDirectory);

                                item.LastBackupDate = DateTime.Now;
                                _logger.LogInformation("Backup completed: {Path}", backupPath);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Error backing up database {Name}", item.Name);
                                ThemedMessageBox.Show($"Error backing up database '{item.Name}':\n{ex.Message}",
                                    "Backup Error", MessageBoxButton.OK, MessageBoxImage.Error);
                            }
                        }

                        await _configurationService.SaveAsync();
                        ThemedMessageBox.Show($"Backed up {dialog.SelectedDatabases.Count} database(s) successfully.",
                            "Backup Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error backing up database");
                ThemedMessageBox.Show($"Error backing up database:\n{ex.Message}", "Backup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
    }

    /// <summary>
    /// Persists the auto-confirm choice made in a backup dialog so the next prompt remembers it.
    /// </summary>
    private async Task SaveAutoConfirmBackupSecondsAsync(int seconds)
    {
        var preferences = _configurationService.Configuration.Preferences;
        if (preferences.AutoConfirmBackupSeconds == seconds)
            return;

        preferences.AutoConfirmBackupSeconds = seconds;
        await _configurationService.SaveAsync();
    }

    /// <summary>
    /// What to ask before a comprehensive repair, including the clips it deletes.
    /// </summary>
    internal static string ComprehensiveRepairQuestion(string databaseName) =>
        $"This will back up and rebuild the database '{databaseName}', empty its Trashcan, and compact it. "
        + "The backup goes into the Repair_Backup folder beside the database.\n\n"
        + "This may take several minutes.\n\nContinue?";

    /// <summary>
    /// Handles ComprehensiveRepairRequestedEvent from menu.
    /// </summary>
    public void Receive(ComprehensiveRepairRequestedEvent message)
    {
        Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (FindWritableDatabase("Comprehensive Repair") is not { } currentDb)
                    return;

                var result = ThemedMessageBox.Show(
                    ComprehensiveRepairQuestion(currentDb.Name),
                    "Comprehensive Repair",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (result != MessageBoxResult.Yes)
                    return;

                var progress = new Progress<string>(p => _logger.LogInformation("Comprehensive Repair: {Message}", p));
                await _databaseManager.WhileClosedAsync(_configurationService.Configuration, currentDb,
                    () => _maintenanceService.ComprehensiveRepairDatabaseAsync(currentDb, progress));
                await _configurationService.SaveAsync(); // The repair compacted the database: remember when

                ThemedMessageBox.Show("Comprehensive database repair completed successfully.", "Repair Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                _logger.LogInformation("Comprehensive database repair completed");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in comprehensive repair");
                ThemedMessageBox.Show($"Error in comprehensive repair:\n{ex.Message}", "Repair Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
    }

    /// <summary>
    /// Handles EmptyTrashRequestedEvent from menu.
    /// </summary>
    public void Receive(EmptyTrashRequestedEvent message)
    {
        Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (FindWritableDatabase("Empty Trash") is not { } currentDb)
                    return;

                var result = ThemedMessageBox.Show(
                    $"Are you sure you want to permanently delete all items in the trash of the database '{currentDb.Name}'?\n\nThis action cannot be undone.",
                    "Empty Trash",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (result != MessageBoxResult.Yes)
                    return;

                var progress = new Progress<string>(p => _logger.LogInformation("Empty Trash: {Message}", p));
                var count = await _maintenanceService.EmptyTrashAsync(currentDb, progress);

                ThemedMessageBox.Show($"Successfully deleted {count} item(s) from trash.", "Empty Trash Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                _logger.LogInformation("Empty trash completed: {Count} items deleted", count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error emptying trash");
                ThemedMessageBox.Show($"Error emptying trash:\n{ex.Message}", "Empty Trash Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
    }

    /// <summary>
    /// Handles RestoreDatabaseRequestedEvent from menu. Restores into the database of the selected collection, or the only
    /// loaded database when there is just one.
    /// </summary>
    public void Receive(RestoreDatabaseRequestedEvent message)
    {
        Application.Current.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                var target = FindRestoreTarget();
                if (target == null)
                {
                    ThemedMessageBox.Show("Select a collection in the database you want to restore, then choose Restore Database again.",
                        "Restore Database", MessageBoxButton.OK, MessageBoxImage.Information);

                    return;
                }

                var (databaseKey, databaseConfig) = target.Value;
                if (databaseConfig.ReadOnly)
                {
                    ThemedMessageBox.Show($"The database '{databaseConfig.Name}' is read-only. Turn off Read Only in its properties before restoring a backup into it.",
                        "Restore Database", MessageBoxButton.OK, MessageBoxImage.Information);

                    return;
                }

                var logger = _serviceProvider.GetRequiredService<ILogger<DatabaseRestoreWizard>>();

                var wizard = new DatabaseRestoreWizard(databaseKey, databaseConfig, _maintenanceService, _databaseManager, logger)
                {
                    Owner = Application.Current.GetDialogOwner(),
                };

                wizard.ShowDialog();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error showing restore wizard");
                ThemedMessageBox.Show($"Error opening restore wizard:\n{ex.Message}", "Restore Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
    }

    /// <summary>
    /// The first loaded database that isn't read-only, which maintenance commands work on. Tells the user when there is none.
    /// </summary>
    private DatabaseConfiguration? FindWritableDatabase(string title)
    {
        var loadedDatabases = _databaseManager.GetLoadedDatabases().ToList();
        var database = loadedDatabases.FirstOrDefault(p => !p.ReadOnly);
        if (database != null)
            return database;

        ThemedMessageBox.Show(loadedDatabases.Count == 0 ? "No database is currently loaded." : "The open databases are all read-only.",
            title, MessageBoxButton.OK, MessageBoxImage.Warning);

        return null;
    }

    private (string DatabaseKey, DatabaseConfiguration Config)? FindRestoreTarget()
    {
        var databases = _configurationService.Configuration.Databases;

        var activeKey = _serviceProvider.GetService<ICollectionService>()?.GetActiveDatabaseKey();
        if (!string.IsNullOrEmpty(activeKey) && databases.TryGetValue(activeKey, out var active) && !string.IsNullOrWhiteSpace(active.FilePath))
            return (activeKey, active);

        var loaded = _databaseManager.GetLoadedDatabases().ToList();
        if (loaded.Count != 1)
            return null;

        var only = databases.FirstOrDefault(p => string.Equals(p.Value.FilePath, loaded[0].FilePath, StringComparison.OrdinalIgnoreCase));

        return only.Key == null ? null : (only.Key, only.Value);
    }

    /// <summary>
    /// Handles SimpleRepairRequestedEvent from menu.
    /// </summary>
    public void Receive(SimpleRepairRequestedEvent message)
    {
        Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (FindWritableDatabase("Simple Repair") is not { } currentDb)
                    return;

                var result = ThemedMessageBox.Show(
                    $"This will run VACUUM on the database '{currentDb.Name}' to reclaim space and optimize performance.\n\nContinue?",
                    "Simple Repair",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result != MessageBoxResult.Yes)
                    return;

                var progress = new Progress<string>(p => _logger.LogInformation("Repair: {Message}", p));
                await _maintenanceService.RepairDatabaseAsync(currentDb, progress);
                await _configurationService.SaveAsync(); // The repair compacted the database: remember when

                ThemedMessageBox.Show("Database repair completed successfully.", "Repair Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                _logger.LogInformation("Simple database repair completed");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error repairing database");
                ThemedMessageBox.Show($"Error repairing database:\n{ex.Message}", "Repair Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
    }

    /// <summary>
    /// Handles RunCleanupNowRequestedEvent from menu.
    /// </summary>
    public void Receive(RunCleanupNowRequestedEvent message)
    {
        Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                var loadedDatabases = _databaseManager.GetLoadedDatabases().ToList();
                if (loadedDatabases.Count == 0)
                {
                    _logger.LogWarning("Cleanup requested but no database is currently loaded");
                    return;
                }

                // Filter to databases that have cleanup enabled
                var cleanupEnabledDatabases = loadedDatabases.Where(p => p.PurgeDays > 0).ToList();

                if (cleanupEnabledDatabases.Count == 0)
                {
                    _logger.LogInformation("Cleanup requested but all loaded databases have cleanup disabled (PurgeDays = 0)");
                    return;
                }

                // Run cleanup on all enabled databases
                var totalPurged = 0;
                var progress = new Progress<string>(p => _logger.LogInformation("Cleanup: {Message}", p));

                foreach (var item in cleanupEnabledDatabases)
                {
                    var count = await _maintenanceService.RunCleanupAsync(item, progress);
                    totalPurged += count;
                    _logger.LogInformation("Cleanup on '{Database}': {Count} clips purged", item.Name, count);
                }

                _logger.LogInformation("Manual cleanup completed: {Total} clips purged across {DatabaseCount} databases", totalPurged, cleanupEnabledDatabases.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error running cleanup");
                ThemedMessageBox.Show($"Error running cleanup:\n{ex.Message}", "Cleanup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
    }
}
