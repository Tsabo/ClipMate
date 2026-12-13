using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;

namespace ClipMate.Core.Services.Abstractions;

/// <summary>
/// Service for performing database maintenance operations including backup, restore, and cleanup.
/// </summary>
public interface IDatabaseMaintenanceService
{
    /// <summary>
    /// Creates a backup of the specified database.
    /// </summary>
    /// <param name="databaseConfig">The database configuration to backup.</param>
    /// <param name="backupDirectory">The directory where the backup ZIP file will be created.</param>
    /// <param name="progress">Optional progress reporter for tracking backup progress.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The full path to the created backup ZIP file.</returns>
    Task<string> BackupDatabaseAsync(DatabaseConfiguration databaseConfig,
        string backupDirectory,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Restores a database from a backup ZIP file.
    /// </summary>
    /// <param name="backupZipPath">The path to the backup ZIP file.</param>
    /// <param name="databaseConfig">The database configuration to restore to.</param>
    /// <param name="progress">Optional progress reporter for tracking restore progress.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task RestoreDatabaseAsync(string backupZipPath,
        DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Empties the trash by permanently deleting all clips marked as deleted.
    /// </summary>
    /// <param name="databaseConfig">The database configuration.</param>
    /// <param name="progress">Optional progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of clips permanently deleted.</returns>
    Task<int> EmptyTrashAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Performs a simple database repair using SQLite VACUUM command, and records it in
    /// <see cref="DatabaseConfiguration.LastVacuumDate" />. The caller saves the configuration.
    /// </summary>
    /// <param name="databaseConfig">The database configuration.</param>
    /// <param name="progress">Optional progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task RepairDatabaseAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Performs a comprehensive database repair including backup, export, rebuild, and cleanup.
    /// </summary>
    /// <param name="databaseConfig">The database configuration.</param>
    /// <param name="progress">Optional progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task ComprehensiveRepairDatabaseAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs cleanup to purge old clips based on the database's PurgeDays setting.
    /// </summary>
    /// <param name="databaseConfig">The database configuration.</param>
    /// <param name="progress">Optional progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of clips purged; none when the database file is missing.</returns>
    Task<int> RunCleanupAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks which databases are due for backup based on their AllowBackup flag and LastBackupDate.
    /// A database that has never been backed up is due once it contains clips and its file is at least
    /// <paramref name="backupIntervalDays" /> old.
    /// </summary>
    /// <param name="allDatabases">All database configurations to check.</param>
    /// <param name="backupIntervalDays">Number of days between backups (default: 7).</param>
    /// <returns>List of databases that need backup.</returns>
    Task<List<DatabaseConfiguration>> CheckBackupDueAsync(IEnumerable<DatabaseConfiguration> allDatabases,
        int backupIntervalDays = 7);

    /// <summary>
    /// Cleans up old backup files (.zip) from the backup directory.
    /// </summary>
    /// <param name="backupDirectory">Directory containing backup files.</param>
    /// <param name="retentionDays">Number of days to keep backup files (default: 14).</param>
    /// <param name="progress">Optional progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of backup files deleted.</returns>
    Task<int> CleanupOldBackupsAsync(string backupDirectory,
        int retentionDays = 14,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Compacts the database with VACUUM when at least a quarter of its file, and at least 10 MB, is free pages, and it
    /// was not compacted in the last 7 days. Records the compaction in <see cref="DatabaseConfiguration.LastVacuumDate" />;
    /// the caller saves the configuration. A missing or read-only database is skipped, and so is one that is busy: the
    /// next idle run tries again. Never throws, except when canceled.
    /// </summary>
    /// <param name="databaseConfig">The database configuration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether the database was compacted.</returns>
    Task<bool> CompactIfNeededAsync(DatabaseConfiguration databaseConfig,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <c>PRAGMA optimize</c> to refresh the query planner's statistics, and checkpoints the write-ahead log back into
    /// the database file so it doesn't keep growing. A missing or read-only database is skipped. Failures are logged,
    /// never thrown, except when canceled.
    /// </summary>
    /// <param name="databaseConfig">The database configuration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task OptimizeAsync(DatabaseConfiguration databaseConfig,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks the database for corruption with PRAGMA quick_check, which skips the index cross-checks of a full
    /// integrity check and so is much faster on a large database. Used at startup.
    /// </summary>
    /// <param name="databaseConfig">Database configuration to check.</param>
    /// <param name="progress">Optional progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// Whether the database is healthy, corrupt, or unavailable (its file is missing or cannot be opened, which is not
    /// corruption).
    /// </returns>
    Task<DatabaseIntegrity> QuickCheckDatabaseAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Performs a full integrity check on the database using PRAGMA integrity_check, which reads every page and
    /// cross-checks every index: thorough, but slow on a large database.
    /// </summary>
    /// <param name="databaseConfig">Database configuration to check.</param>
    /// <param name="progress">Optional progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// Whether the database is healthy, corrupt, or unavailable (its file is missing or cannot be opened, which is not
    /// corruption).
    /// </returns>
    Task<DatabaseIntegrity> CheckDatabaseIntegrityAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);
}
