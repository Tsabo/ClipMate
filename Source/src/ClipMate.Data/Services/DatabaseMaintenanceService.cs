using System.IO.Compression;
using ClipMate.Core.Constants;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClipMate.Data.Services;

/// <summary>
/// Service for performing database maintenance operations.
/// </summary>
public class DatabaseMaintenanceService : IDatabaseMaintenanceService
{
    // SQLITE_BUSY and SQLITE_LOCKED: another connection holds a lock the statement needs
    private const int _sqliteBusy = 5;
    private const int _sqliteLocked = 6;

    // SQLITE_CANTOPEN: the file could not be opened at all, as opposed to SQLITE_CORRUPT or SQLITE_NOTADB
    private const int _sqliteCantOpen = 14;

    // Idle compaction runs only when at least this share of the file, and at least this much, is free pages
    private const int _compactFreeFractionDenominator = 4;
    private const long _compactMinimumFreeBytes = 10L * 1024 * 1024;

    // How long a busy database is waited for during idle maintenance before trying again on the next idle run
    private const int _maintenanceBusyTimeoutSeconds = 5;

    // Idle compaction runs at most once in this long per database
    private static readonly TimeSpan _compactMinimumInterval = TimeSpan.FromDays(7);

    // Every SQLite database file starts with this 16-byte header
    private static readonly byte[] _sqliteHeader = "SQLite format 3\0"u8.ToArray();

    private readonly ILogger<DatabaseMaintenanceService> _logger;
    private readonly IMessenger? _messenger;
    private readonly TimeProvider _timeProvider;

    public DatabaseMaintenanceService(ILogger<DatabaseMaintenanceService> logger, TimeProvider? timeProvider = null, IMessenger? messenger = null)
    {
        _logger = logger;
        _messenger = messenger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<string> BackupDatabaseAsync(DatabaseConfiguration databaseConfig,
        string backupDirectory,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        progress?.Report($"Starting backup of database '{databaseConfig.Name}'...");

        var expandedDbFile = Environment.ExpandEnvironmentVariables(databaseConfig.FilePath);
        var expandedBackupPath = Environment.ExpandEnvironmentVariables(backupDirectory);

        // Ensure backup directory exists
        Directory.CreateDirectory(expandedBackupPath);

        // Generate backup filename
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
        var backupFileName = $"ClipMate_DB_{SanitizeFileName(databaseConfig.Name)}_{timestamp}.zip";
        var backupZipPath = Path.Join(expandedBackupPath, backupFileName);

        progress?.Report($"Creating backup file: {backupFileName}");

        // Database files to backup
        var dbFile = expandedDbFile;
        var dbShmFile = $"{expandedDbFile}-shm";
        var dbWalFile = $"{expandedDbFile}-wal";

        if (!File.Exists(dbFile))
            throw new FileNotFoundException($"Database file not found: {dbFile}");

        // Checkpoint WAL and close all connections for THIS specific database. The checkpoint writes to the database
        // file, so a read-only one keeps its WAL file, which goes into the backup with it.
        var optionsBuilder = new DbContextOptionsBuilder<ClipMateDbContext>();
        optionsBuilder.UseSqlite($"Data Source={dbFile}");

        await using (var context = new ClipMateDbContext(optionsBuilder.Options))
        {
            try
            {
                // Force SQLite to checkpoint the WAL file
                if (!databaseConfig.ReadOnly)
                    await context.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE);", cancellationToken);
                await context.Database.CloseConnectionAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to checkpoint WAL for database: {DbFile}", dbFile);
            }
        }

        // Force garbage collection to release file handles
        SqliteConnection.ClearAllPools();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        await Task.Delay(200, cancellationToken);

        // Create backup ZIP
        progress?.Report("Compressing database files...");
        await using (var archive = await ZipFile.OpenAsync(backupZipPath, ZipArchiveMode.Create, cancellationToken))
        {
            // Add main database file (using FileShare.ReadWrite to allow SQLite concurrent access)
            var entry = archive.CreateEntry(Path.GetFileName(dbFile), CompressionLevel.Optimal);
            await using (var entryStream = await entry.OpenAsync(cancellationToken))
            await using (var fileStream = new FileStream(dbFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                await fileStream.CopyToAsync(entryStream, cancellationToken);
            }

            progress?.Report($"Added: {Path.GetFileName(dbFile)}");

            // Add WAL and SHM files if they exist (using FileShare.ReadWrite)
            if (File.Exists(dbShmFile))
            {
                var shmEntry = archive.CreateEntry(Path.GetFileName(dbShmFile), CompressionLevel.Optimal);
                await using (var entryStream = await shmEntry.OpenAsync(cancellationToken))
                await using (var fileStream = new FileStream(dbShmFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    await fileStream.CopyToAsync(entryStream, cancellationToken);
                }

                progress?.Report($"Added: {Path.GetFileName(dbShmFile)}");
            }

            if (File.Exists(dbWalFile))
            {
                var walEntry = archive.CreateEntry(Path.GetFileName(dbWalFile), CompressionLevel.Optimal);
                await using (var entryStream = await walEntry.OpenAsync(cancellationToken))
                await using (var fileStream = new FileStream(dbWalFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    await fileStream.CopyToAsync(entryStream, cancellationToken);
                }

                progress?.Report($"Added: {Path.GetFileName(dbWalFile)}");
            }
        }

        progress?.Report($"Backup completed: {backupZipPath}");
        _logger.LogInformation("Database backup created: {BackupPath}", backupZipPath);

        return backupZipPath;
    }

    /// <inheritdoc />
    public async Task RestoreDatabaseAsync(string backupZipPath,
        DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfReadOnly(databaseConfig);
        progress?.Report($"Starting restore of database '{databaseConfig.Name}'...");

        if (string.IsNullOrWhiteSpace(databaseConfig.FilePath))
            throw new ArgumentException($"Database '{databaseConfig.Name}' has no file to restore to.", nameof(databaseConfig));

        if (!File.Exists(backupZipPath))
            throw new FileNotFoundException($"Backup file not found: {backupZipPath}");

        var dbFile = Path.GetFullPath(Environment.ExpandEnvironmentVariables(databaseConfig.FilePath));
        var dbDirectory = Path.GetDirectoryName(dbFile) ?? throw new InvalidOperationException($"Cannot determine the folder of database file: {dbFile}");

        // Check the backup before touching the current database
        progress?.Report("Checking backup file...");
        var backup = await ReadBackupAsync(backupZipPath, cancellationToken);

        // Close all connections to the database
        progress?.Report("Closing database connections...");
        var optionsBuilder = new DbContextOptionsBuilder<ClipMateDbContext>();
        optionsBuilder.UseSqlite($"Data Source={dbFile}");

        await using (var context = new ClipMateDbContext(optionsBuilder.Options))
        {
            try
            {
                await context.Database.CloseConnectionAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to close database connections for: {DbFile}", dbFile);
            }
        }

        // Give time for connections to close
        await Task.Delay(500, cancellationToken);

        // Force SQLite to release all connection pools
        SqliteConnection.ClearAllPools();
        GC.Collect();
        GC.WaitForPendingFinalizers();

        var dbWalFile = $"{dbFile}-wal";

        Directory.CreateDirectory(dbDirectory);

        // Backup current database before overwriting
        if (File.Exists(dbFile))
        {
            progress?.Report("Creating safety backup of current database...");
            var safetyBackupDir = Path.Join(dbDirectory, "Restore_Backup");
            Directory.CreateDirectory(safetyBackupDir);
            var safetyTimestamp = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
            var safetyCopy = Path.Join(safetyBackupDir, $"{SanitizeFileName(databaseConfig.Name)}_{safetyTimestamp}.db");
            File.Copy(dbFile, safetyCopy, true);

            // After a crash, the newest clips are only in the write-ahead log
            if (File.Exists(dbWalFile))
                File.Copy(dbWalFile, $"{safetyCopy}-wal", true);
        }

        // Unpack the backup completely before replacing anything. Its files get this database's file name, whatever the
        // backed-up database was called.
        progress?.Report("Restoring database files...");
        var restoredFile = $"{dbFile}.restored";
        var restoredWalFile = $"{restoredFile}-wal";
        try
        {
            await using (var archive = await ZipFile.OpenReadAsync(backupZipPath, cancellationToken))
            {
                await ExtractAsync(archive, backup.DatabaseEntry, restoredFile, cancellationToken);
                if (backup.WalEntry != null)
                    await ExtractAsync(archive, backup.WalEntry, restoredWalFile, cancellationToken);
            }

            ReplaceDatabaseFile(restoredFile, dbFile);

            // SQLite makes the -shm file again from this one, so the backup's isn't needed
            if (backup.WalEntry != null)
                File.Move(restoredWalFile, dbWalFile, true);

            progress?.Report($"Restored: {Path.GetFileName(dbFile)}");
        }
        finally
        {
            File.Delete(restoredFile);
            File.Delete(restoredWalFile);
        }

        progress?.Report("Database restore completed successfully.");
        _logger.LogInformation("Database restored from backup: {BackupPath}", backupZipPath);
    }

    /// <summary>
    /// Finds the database file of a ClipMate backup, and its WAL and SHM files if it has them. A ClipMate backup holds one
    /// SQLite database and nothing else; anything else (a ClipMate 7 backup, for one) is refused with a message saying so.
    /// </summary>
    internal static async Task<RestoreBackup> ReadBackupAsync(string backupZipPath, CancellationToken cancellationToken)
    {
        ZipArchive archive;
        try
        {
            archive = await ZipFile.OpenReadAsync(backupZipPath, cancellationToken);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException(NotAClipMateBackup(backupZipPath), ex);
        }

        await using (archive)
        {
            var files = archive.Entries.Where(p => !string.IsNullOrEmpty(p.Name)).ToList();

            string? databaseName = null;
            ZipArchiveEntry? databaseEntry = null;
            foreach (var item in files.Where(p => !IsSidecar(p.Name)))
            {
                if (databaseEntry != null || !await IsSqliteDatabaseAsync(item, cancellationToken))
                    throw new InvalidDataException(NotAClipMateBackup(backupZipPath));

                databaseEntry = item;
                databaseName = item.Name;
            }

            if (databaseEntry == null || databaseName == null)
                throw new InvalidDataException(NotAClipMateBackup(backupZipPath));

            var walEntry = files.FirstOrDefault(p => string.Equals(p.Name, $"{databaseName}-wal", StringComparison.OrdinalIgnoreCase));
            var shmEntry = files.FirstOrDefault(p => string.Equals(p.Name, $"{databaseName}-shm", StringComparison.OrdinalIgnoreCase));

            if (files.Count != 1 + (walEntry == null ? 0 : 1) + (shmEntry == null ? 0 : 1))
                throw new InvalidDataException(NotAClipMateBackup(backupZipPath));

            return new RestoreBackup(databaseEntry.FullName, walEntry?.FullName, shmEntry?.FullName);
        }

        static bool IsSidecar(string name) =>
            name.EndsWith("-wal", StringComparison.OrdinalIgnoreCase) || name.EndsWith("-shm", StringComparison.OrdinalIgnoreCase);
    }

    private static string NotAClipMateBackup(string backupZipPath) =>
        $"'{Path.GetFileName(backupZipPath)}' is not a ClipMate backup. Restore only reads backups made by Backup Database in this "
        + "version of ClipMate. To bring in clips from ClipMate 7, use Import ClipMate 7... on the Databases tab of Options.";

    private static async Task<bool> IsSqliteDatabaseAsync(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        var buffer = new byte[_sqliteHeader.Length];

        await using var stream = await entry.OpenAsync(cancellationToken);
        var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, cancellationToken);

        return read == buffer.Length && buffer.AsSpan().SequenceEqual(_sqliteHeader);
    }

    private static async Task ExtractAsync(ZipArchive archive, string entryName, string destinationFile, CancellationToken cancellationToken)
    {
        var entry = archive.GetEntry(entryName) ?? throw new InvalidDataException($"Backup entry missing: {entryName}");

        await using var source = await entry.OpenAsync(cancellationToken);
        await using var destination = new FileStream(destinationFile, FileMode.Create, FileAccess.Write, FileShare.None);
        await source.CopyToAsync(destination, cancellationToken);
    }

    /// <summary>
    /// The entries of a ClipMate backup ZIP: its database file, and its WAL and SHM files when it has them.
    /// </summary>
    internal sealed record RestoreBackup(string DatabaseEntry, string? WalEntry, string? ShmEntry);

    /// <inheritdoc />
    public async Task<int> EmptyTrashAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfReadOnly(databaseConfig);
        progress?.Report($"Emptying trash for database '{databaseConfig.Name}'...");

        var dbFile = Environment.ExpandEnvironmentVariables(databaseConfig.FilePath);

        var optionsBuilder = new DbContextOptionsBuilder<ClipMateDbContext>();
        optionsBuilder.UseSqlite($"Data Source={dbFile}");

        await using var context = new ClipMateDbContext(optionsBuilder.Options);

        // Count deleted clips
        var deletedCount = await context.Clips
            .Where(p => p.Del)
            .CountAsync(cancellationToken);

        if (deletedCount == 0)
        {
            progress?.Report("No clips in trash to delete.");
            return 0;
        }

        progress?.Report($"Found {deletedCount} deleted clips. Permanently removing...");

        // Delete clips and their associated data
        await context.Database.ExecuteSqlAsync(
            $"DELETE FROM Clips WHERE Del = 1",
            cancellationToken);

        await context.SaveChangesAsync(cancellationToken);

        // Explicitly close the connection to release file locks
        await context.Database.CloseConnectionAsync();

        progress?.Report($"Successfully deleted {deletedCount} clips from trash.");
        _logger.LogInformation("Emptied trash: {Count} clips deleted from database '{Database}'",
            deletedCount, databaseConfig.Name);

        _messenger?.Send(new TrashPurgedEvent());
        return deletedCount;
    }

    /// <inheritdoc />
    public async Task RepairDatabaseAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfReadOnly(databaseConfig);
        progress?.Report($"Repairing database '{databaseConfig.Name}'...");

        var dbFile = Environment.ExpandEnvironmentVariables(databaseConfig.FilePath);

        if (!File.Exists(dbFile))
            throw new FileNotFoundException($"Database file not found: {dbFile}");

        progress?.Report("Closing database connections...");
        var optionsBuilder = new DbContextOptionsBuilder<ClipMateDbContext>();
        optionsBuilder.UseSqlite($"Data Source={dbFile}");

        await using (var context = new ClipMateDbContext(optionsBuilder.Options))
        {
            try
            {
                await context.Database.CloseConnectionAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to close database connections for: {DbFile}", dbFile);
            }
        }

        await Task.Delay(100, cancellationToken);

        progress?.Report("Running VACUUM to compact and repair database...");

        // Open direct connection to run VACUUM
        var connectionString = $"Data Source={dbFile}";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await VacuumAsync(connection, cancellationToken);
        databaseConfig.LastVacuumDate = _timeProvider.GetLocalNow().DateTime;

        progress?.Report("Database repair completed successfully.");
        _logger.LogInformation("Database repaired: {Database}", databaseConfig.Name);
    }

    /// <inheritdoc />
    public async Task ComprehensiveRepairDatabaseAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfReadOnly(databaseConfig);
        progress?.Report($"Starting comprehensive repair of database '{databaseConfig.Name}'...");

        // Step 1: Create automatic backup
        progress?.Report("Step 1/5: Creating automatic backup...");
        var dbFile = Environment.ExpandEnvironmentVariables(databaseConfig.FilePath);
        var dbDirectory = Path.GetDirectoryName(dbFile) ?? throw new InvalidOperationException("Cannot determine database directory");
        var repairBackupDir = Path.Join(dbDirectory, "Repair_Backup");
        Directory.CreateDirectory(repairBackupDir);

        await BackupDatabaseAsync(databaseConfig, repairBackupDir, progress, cancellationToken);

        // Step 2: Rebuild. First, because a damaged database shouldn't be changed before that has worked.
        progress?.Report("Step 2/5: Rebuilding database...");
        await RebuildDatabaseAsync(databaseConfig, progress, cancellationToken);

        // Step 3: Empty trash
        progress?.Report("Step 3/5: Emptying trash...");
        await EmptyTrashAsync(databaseConfig, progress, cancellationToken);

        // Step 4: Run cleanup
        progress?.Report("Step 4/5: Running cleanup to purge old clips...");
        await RunCleanupAsync(databaseConfig, progress, cancellationToken);

        // Step 5: Vacuum
        progress?.Report("Step 5/5: Compacting database...");
        await RepairDatabaseAsync(databaseConfig, progress, cancellationToken);

        progress?.Report("Comprehensive repair completed successfully.");
        _logger.LogInformation("Comprehensive repair completed for database: {Database}", databaseConfig.Name);
    }

    /// <inheritdoc />
    public async Task<int> RunCleanupAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (databaseConfig.ReadOnly)
        {
            _logger.LogDebug("Skipping cleanup of read-only database '{Name}'", databaseConfig.Name);
            return 0;
        }

        progress?.Report($"Running cleanup for database '{databaseConfig.Name}'...");

        if (databaseConfig.PurgeDays <= 0)
        {
            progress?.Report("Cleanup is disabled (PurgeDays = 0).");
            return 0;
        }

        var dbFile = Environment.ExpandEnvironmentVariables(databaseConfig.FilePath);
        if (!File.Exists(dbFile))
        {
            progress?.Report($"Database file not found: {dbFile}");
            _logger.LogWarning("Database file not found, skipping cleanup: {DbFile}", dbFile);
            return 0;
        }

        var optionsBuilder = new DbContextOptionsBuilder<ClipMateDbContext>();
        optionsBuilder.UseSqlite($"Data Source={dbFile}");

        await using var context = new ClipMateDbContext(optionsBuilder.Options);

        var cutoffDate = DateTimeOffset.UtcNow.AddDays(-databaseConfig.PurgeDays);
        progress?.Report($"Purging clips older than {databaseConfig.PurgeDays} days (before {cutoffDate:yyyy-MM-dd})...");

        // Use raw SQL with parameterized query - DateTimeOffset stored as ticks in SQLite
        var cutoffTicks = cutoffDate.UtcTicks;

        // Count clips to be purged (only clips marked as deleted)
        var countResult = await context.Database
            .SqlQuery<int>($"SELECT COUNT(*) as Value FROM Clips WHERE Del = 1 AND DelDate IS NOT NULL AND DelDate < {cutoffTicks}")
            .ToListAsync(cancellationToken);

        var purgeCount = countResult.FirstOrDefault();

        if (purgeCount == 0)
        {
            progress?.Report("No clips to purge.");
            return 0;
        }

        progress?.Report($"Found {purgeCount} clips to purge. Deleting...");

        // Delete old clips using parameterized query (only clips marked as deleted)
        await context.Database.ExecuteSqlAsync(
            $"DELETE FROM Clips WHERE Del = 1 AND DelDate IS NOT NULL AND DelDate < {cutoffTicks}",
            cancellationToken);

        // Explicitly close the connection to release file locks
        await context.Database.CloseConnectionAsync();

        progress?.Report($"Successfully purged {purgeCount} old clips.");
        _logger.LogInformation("Cleanup completed: {Count} clips purged from database '{Database}'",
            purgeCount, databaseConfig.Name);

        _messenger?.Send(new TrashPurgedEvent());
        return purgeCount;
    }

    /// <inheritdoc />
    public async Task<List<DatabaseConfiguration>> CheckBackupDueAsync(IEnumerable<DatabaseConfiguration> allDatabases,
        int backupIntervalDays = 7)
    {
        var databasesDue = new List<DatabaseConfiguration>();

        foreach (var item in allDatabases)
        {
            if (!item.AllowBackup)
                continue;

            // Check if never backed up
            if (item.LastBackupDate == null)
            {
                // A database that has never been backed up is due one interval after it was created, so a database
                // that was just created, added or imported doesn't prompt on the next start
                if (GetDatabaseCreationTime(item) is { } createdAt && DateTime.Now < createdAt.AddDays(backupIntervalDays))
                    continue;

                // For fresh installs with empty databases, don't prompt for backup
                // Only prompt if the database has clips to back up
                var clipCount = await GetDatabaseClipCountAsync(item);
                if (clipCount > 0)
                    databasesDue.Add(item);
                
                continue;
            }

            // Check if backup is overdue based on interval
            var nextBackupDue = item.LastBackupDate.Value.AddDays(backupIntervalDays);
            if (DateTime.Now >= nextBackupDue)
                databasesDue.Add(item);
        }

        return databasesDue;
    }
    
    /// <summary>
    /// Gets when the database file was created, or null if it doesn't exist.
    /// </summary>
    private static DateTime? GetDatabaseCreationTime(DatabaseConfiguration databaseConfig)
    {
        var dbFile = Environment.ExpandEnvironmentVariables(databaseConfig.FilePath);

        return File.Exists(dbFile)
            ? File.GetCreationTime(dbFile)
            : null;
    }

    /// <summary>
    /// Gets the number of clips in a database (excluding deleted clips).
    /// </summary>
    private async Task<long> GetDatabaseClipCountAsync(DatabaseConfiguration databaseConfig)
    {
        try
        {
            var dbFile = Environment.ExpandEnvironmentVariables(databaseConfig.FilePath);
            
            if (!File.Exists(dbFile))
                return 0; // Database doesn't exist yet, no clips to backup
            
            var optionsBuilder = new DbContextOptionsBuilder<ClipMateDbContext>();
            optionsBuilder.UseSqlite($"Data Source={dbFile}");
            
            await using var context = new ClipMateDbContext(optionsBuilder.Options);
            return await context.Clips.LongCountAsync(p => !p.Del);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get clip count for database '{Database}'. Assuming database has clips.", databaseConfig.Name);
            // If we can't determine the count (e.g., query fails), 
            // assume it has clips to avoid skipping legitimate backups
            return 1;
        }
    }

    /// <inheritdoc />
    public Task<int> CleanupOldBackupsAsync(string backupDirectory,
        int retentionDays = 14,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        progress?.Report($"Cleaning up backup files older than {retentionDays} days...");

        var expandedBackupPath = Environment.ExpandEnvironmentVariables(backupDirectory);

        // Validate backup directory exists
        if (!Directory.Exists(expandedBackupPath))
        {
            progress?.Report("Backup directory does not exist. Skipping cleanup.");
            return Task.FromResult(0);
        }

        // Calculate cutoff date based on retention policy
        var cutoffDate = DateTime.Now.AddDays(-retentionDays);
        var backupFiles = Directory.GetFiles(expandedBackupPath, "ClipMate_DB_*.zip");
        var deletedCount = 0;

        // Delete backup files older than retention period
        foreach (var item in backupFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var fileInfo = new FileInfo(item);
            if (fileInfo.LastWriteTime >= cutoffDate)
                continue;

            try
            {
                File.Delete(item);
                deletedCount++;
                progress?.Report($"Deleted old backup: {fileInfo.Name}");
                _logger.LogInformation("Deleted old backup file: {BackupFile} (Age: {Age} days)",
                    item, (DateTime.Now - fileInfo.LastWriteTime).TotalDays);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete old backup file: {BackupFile}", item);
                progress?.Report($"Warning: Could not delete {fileInfo.Name}");
            }
        }

        progress?.Report($"Cleanup complete. Deleted {deletedCount} old backup file(s).");
        return Task.FromResult(deletedCount);
    }

    /// <inheritdoc />
    public async Task<bool> CompactIfNeededAsync(DatabaseConfiguration databaseConfig,
        CancellationToken cancellationToken = default)
    {
        if (databaseConfig.ReadOnly)
        {
            _logger.LogDebug("Skipping compaction of read-only database '{Name}'", databaseConfig.Name);
            return false;
        }

        var dbFile = Environment.ExpandEnvironmentVariables(databaseConfig.FilePath);
        if (!File.Exists(dbFile))
        {
            _logger.LogDebug("Skipping compaction of database '{Name}': its file is missing: {DbFile}", databaseConfig.Name, dbFile);
            return false;
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        if (!IsCompactionDue(databaseConfig.LastVacuumDate, now))
        {
            _logger.LogDebug("Skipping compaction of database '{Name}': it was compacted on {LastVacuumDate}",
                databaseConfig.Name, databaseConfig.LastVacuumDate);

            return false;
        }

        try
        {
            await using var connection = CreateMaintenanceConnection(dbFile);
            await connection.OpenAsync(cancellationToken);

            var pageSize = await ReadPragmaAsync(connection, "page_size", cancellationToken);
            var pageCount = await ReadPragmaAsync(connection, "page_count", cancellationToken);
            var freelistCount = await ReadPragmaAsync(connection, "freelist_count", cancellationToken);

            if (!IsWorthCompacting(pageCount, freelistCount, pageSize))
            {
                _logger.LogDebug("Skipping compaction of database '{Name}': {FreePages} of {Pages} pages are free",
                    databaseConfig.Name, freelistCount, pageCount);

                return false;
            }

            _logger.LogInformation("Compacting database '{Name}': {FreeMegabytes:F1} MB of {TotalMegabytes:F1} MB is free space",
                databaseConfig.Name, ToMegabytes(freelistCount * pageSize), ToMegabytes(pageCount * pageSize));

            await VacuumAsync(connection, cancellationToken);
            databaseConfig.LastVacuumDate = now;

            _logger.LogInformation("Compacted database '{Name}': the file is now {Megabytes:F1} MB",
                databaseConfig.Name, ToMegabytes(new FileInfo(dbFile).Length));

            return true;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is _sqliteBusy or _sqliteLocked)
        {
            _logger.LogWarning("Database '{Name}' is busy; compaction will be tried again at the next idle maintenance: {Message}",
                databaseConfig.Name, ex.Message);

            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to compact database '{Name}'", databaseConfig.Name);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task OptimizeAsync(DatabaseConfiguration databaseConfig,
        CancellationToken cancellationToken = default)
    {
        if (databaseConfig.ReadOnly)
        {
            _logger.LogDebug("Skipping optimize of read-only database '{Name}'", databaseConfig.Name);
            return;
        }

        var dbFile = Environment.ExpandEnvironmentVariables(databaseConfig.FilePath);
        if (!File.Exists(dbFile))
        {
            _logger.LogDebug("Skipping optimize of database '{Name}': its file is missing: {DbFile}", databaseConfig.Name, dbFile);
            return;
        }

        try
        {
            await using var connection = CreateMaintenanceConnection(dbFile);
            await connection.OpenAsync(cancellationToken);

            await using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA optimize;";
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            var checkpoint = await CheckpointAsync(connection, cancellationToken);
            _logger.LogDebug("Optimized database '{Name}' (WAL checkpoint: {Checkpoint})", databaseConfig.Name, checkpoint);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to optimize database '{Name}'", databaseConfig.Name);
        }
    }

    private static void ThrowIfReadOnly(DatabaseConfiguration databaseConfig)
    {
        if (databaseConfig.ReadOnly)
            throw new InvalidOperationException(DatabaseMessages.ReadOnly);
    }

    /// <summary>
    /// Whether enough of a database's file is free pages for compacting it to be worth the time and the disk writes.
    /// </summary>
    internal static bool IsWorthCompacting(long pageCount, long freelistCount, long pageSize) =>
        pageCount > 0
        && freelistCount * _compactFreeFractionDenominator >= pageCount
        && freelistCount * pageSize >= _compactMinimumFreeBytes;

    /// <summary>
    /// Whether enough time has passed since the database was last compacted for idle maintenance to compact it again.
    /// </summary>
    internal static bool IsCompactionDue(DateTime? lastVacuumDate, DateTime now) =>
        lastVacuumDate is not { } last || now - last >= _compactMinimumInterval;

    /// <summary>
    /// Creates (without opening) a connection for idle maintenance that never creates a missing file, waits only briefly
    /// for a busy database, and is not pooled, so the file isn't held open afterwards (the daily offline time needs it
    /// closed).
    /// </summary>
    private static SqliteConnection CreateMaintenanceConnection(string dbFile) =>
        new(new SqliteConnectionStringBuilder
        {
            DataSource = dbFile,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
            DefaultTimeout = _maintenanceBusyTimeoutSeconds,
        }.ToString());

    /// <summary>
    /// Rebuilds the database file without its free pages, then checkpoints the write-ahead log: in WAL mode the rebuilt
    /// database is written to the log, and the file only shrinks once the log is copied back into it.
    /// </summary>
    private static async Task VacuumAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "VACUUM;";
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await CheckpointAsync(connection, cancellationToken);
    }

    /// <summary>
    /// Copies the write-ahead log back into the database file and empties it. Does nothing to a database that isn't in WAL
    /// mode. Returns SQLite's result: whether a reader kept the checkpoint from finishing, the log's size in pages, and
    /// how many of those pages were copied back.
    /// </summary>
    private static async Task<string> CheckpointAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return "no result";

        return $"busy={reader.GetInt64(0)}, log={reader.GetInt64(1)}, checkpointed={reader.GetInt64(2)}";
    }

    private static async Task<long> ReadPragmaAsync(SqliteConnection connection, string pragma, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA {pragma};";

        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken));
    }

    private static double ToMegabytes(long bytes) => bytes / (1024.0 * 1024.0);

    /// <inheritdoc />
    public Task<DatabaseIntegrity> QuickCheckDatabaseAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default) =>
        CheckIntegrityAsync(databaseConfig, "quick_check", progress, cancellationToken);

    /// <inheritdoc />
    public Task<DatabaseIntegrity> CheckDatabaseIntegrityAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default) =>
        CheckIntegrityAsync(databaseConfig, "integrity_check", progress, cancellationToken);

    /// <summary>
    /// Runs an integrity-checking pragma (<c>quick_check</c> or <c>integrity_check</c>) on the database.
    /// </summary>
    private async Task<DatabaseIntegrity> CheckIntegrityAsync(DatabaseConfiguration databaseConfig,
        string pragma,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report($"Checking integrity of database '{databaseConfig.Name}'...");

        var expandedDbFile = Environment.ExpandEnvironmentVariables(databaseConfig.FilePath);

        // Validate database file exists
        if (!File.Exists(expandedDbFile))
        {
            progress?.Report($"Database file not found: {expandedDbFile}");
            _logger.LogWarning("Database file not found during integrity check: {DbFile}", expandedDbFile);
            return DatabaseIntegrity.Unavailable;
        }

        try
        {
            var connectionString = $"Data Source={expandedDbFile}";
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA {pragma};";

            // SQLite returns a single row "ok" if the database is healthy, or one row per problem found if not
            var results = new List<string>();
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                    results.Add(reader.IsDBNull(0) ? string.Empty : reader.GetString(0));
            }

            if (results is [var only] && only.Equals("ok", StringComparison.OrdinalIgnoreCase))
            {
                progress?.Report("Database integrity check passed.");
                _logger.LogInformation("Database integrity check ({Pragma}) passed for: {DbFile}", pragma, expandedDbFile);
                return DatabaseIntegrity.Healthy;
            }

            var resultString = string.Join(Environment.NewLine, results);
            progress?.Report($"Database integrity check FAILED: {resultString}");
            _logger.LogError("Database integrity check ({Pragma}) failed for: {DbFile}. Result: {Result}",
                pragma, expandedDbFile, resultString);

            return DatabaseIntegrity.Corrupt;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == _sqliteCantOpen)
        {
            // The file exists but can't be opened (locked, no permission, or its folder went away): not corruption
            progress?.Report($"Database file cannot be opened: {ex.Message}");
            _logger.LogWarning(ex, "Database file cannot be opened during integrity check: {DbFile}", expandedDbFile);
            return DatabaseIntegrity.Unavailable;
        }
        catch (Exception ex)
        {
            progress?.Report($"Error during integrity check: {ex.Message}");
            _logger.LogError(ex, "Exception during database integrity check for: {DbFile}", expandedDbFile);
            return DatabaseIntegrity.Corrupt;
        }
    }

    /// <summary>
    /// Writes everything that can be read from the database to a new file, with new indexes, and puts that in its place
    /// once it is known to be sound. When it can't be read, the database stays as it is and this throws.
    /// </summary>
    private async Task RebuildDatabaseAsync(DatabaseConfiguration databaseConfig,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var dbFile = Environment.ExpandEnvironmentVariables(databaseConfig.FilePath);
        var rebuiltFile = $"{dbFile}.rebuilt";
        File.Delete(rebuiltFile);

        try
        {
            progress?.Report("Copying data to new database...");
            await using (var connection = CreateMaintenanceConnection(dbFile))
            {
                await connection.OpenAsync(cancellationToken);
                await using var command = connection.CreateCommand();
                command.CommandText = "VACUUM INTO $file;";
                command.Parameters.AddWithValue("$file", rebuiltFile);
                command.CommandTimeout = 0;
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            // The copy takes the indexes over as they are, damage included, so make them again from the data
            progress?.Report("Rebuilding indexes...");
            await using (var connection = CreateMaintenanceConnection(rebuiltFile))
            {
                await connection.OpenAsync(cancellationToken);
                await using var command = connection.CreateCommand();
                command.CommandText = "REINDEX;";
                command.CommandTimeout = 0;
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            var rebuilt = new DatabaseConfiguration { Name = databaseConfig.Name, FilePath = rebuiltFile };
            if (await CheckDatabaseIntegrityAsync(rebuilt, progress, cancellationToken) != DatabaseIntegrity.Healthy)
                throw new InvalidDataException($"The database '{databaseConfig.Name}' is too damaged to rebuild. It has not been changed.");

            progress?.Report("Replacing old database with rebuilt version...");
            ReplaceDatabaseFile(rebuiltFile, dbFile);
        }
        catch
        {
            SqliteConnection.ClearAllPools();
            File.Delete(rebuiltFile);
            throw;
        }

        progress?.Report("Database rebuilt successfully.");
    }

    /// <summary>
    /// Puts <paramref name="newFile" /> in the place of the database file. The old database's write-ahead log must not be
    /// applied to the new one, but may hold its newest clips, so it is only deleted once the file has been replaced.
    /// </summary>
    private static void ReplaceDatabaseFile(string newFile, string dbFile)
    {
        // Pooled connections keep the file in use
        SqliteConnection.ClearAllPools();

        var walFile = $"{dbFile}-wal";
        var oldWalFile = $"{dbFile}-wal.old";
        var hasWal = File.Exists(walFile);
        if (hasWal)
            File.Move(walFile, oldWalFile, true);

        try
        {
            File.Move(newFile, dbFile, true);
        }
        catch
        {
            if (hasWal)
                File.Move(oldWalFile, walFile);

            throw;
        }

        File.Delete(oldWalFile);
        File.Delete($"{dbFile}-shm");
    }

    private static string SanitizeFileName(string fileName)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        return string.Join("_", fileName.Split(invalidChars, StringSplitOptions.RemoveEmptyEntries));
    }
}
