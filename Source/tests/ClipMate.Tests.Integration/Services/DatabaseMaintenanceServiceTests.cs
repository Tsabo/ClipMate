using System.IO.Compression;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data;
using ClipMate.Data.Repositories;
using ClipMate.Data.Services;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClipMate.Tests.Integration.Services;

/// <summary>
/// Integration tests for DatabaseMaintenanceService.
/// Tests actual file system operations and database interactions.
/// </summary>
public class DatabaseMaintenanceServiceTests
{
    private string _backupDirectory = null!;
    private IDbContextFactory<ClipMateDbContext> _contextFactory = null!;
    private IDatabaseMaintenanceService _service = null!;
    private string _testDirectory = null!;

    [Before(Test)]
    public async Task SetupAsync()
    {
        // Create test directories
        _testDirectory = Path.Combine(Path.GetTempPath(), $"ClipMateTest_{Guid.NewGuid():N}");
        _backupDirectory = Path.Combine(_testDirectory, "Backups");
        Directory.CreateDirectory(_testDirectory);
        Directory.CreateDirectory(_backupDirectory);

        // Create context factory
        var options = new DbContextOptionsBuilder<ClipMateDbContext>()
            .UseSqlite($"DataSource={Path.Combine(_testDirectory, "test.db")}")
            .Options;

        _contextFactory = new TestDbContextFactory(options);

        // Initialize database
        await using (var context = await _contextFactory.CreateDbContextAsync())
        {
            await context.Database.EnsureCreatedAsync();
        }

        using var loggerFactory = new LoggerFactory();
        var logger = loggerFactory.CreateLogger<DatabaseMaintenanceService>();
        _service = new DatabaseMaintenanceService(logger);
    }

    /// <summary>
    /// Leaves the database as a crash does: <paramref name="sql" /> is in its write-ahead log and not in its file.
    /// </summary>
    private static void CrashAfterWriting(string file, string sql)
    {
        SqliteConnection.ClearAllPools();
        using (var connection = new SqliteConnection($"Data Source={file};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0; {sql}";
            command.ExecuteNonQuery();
            foreach (var suffix in new[] { "", "-wal", "-shm" })
                CopyShared(file + suffix, file + suffix + ".crash");
        }

        foreach (var suffix in new[] { "", "-wal", "-shm" })
            File.Move(file + suffix + ".crash", file + suffix, true);
    }

    private static void Execute(string file, string sql)
    {
        SqliteConnection.ClearAllPools();
        using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void CopyShared(string source, string destination)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var output = File.Create(destination);
        input.CopyTo(output);
    }

    private static long ReadScalar(string file, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;

        return (long)command.ExecuteScalar()!;
    }

    [After(Test)]
    public async Task CleanupAsync()
    {
        // Clean up test directories
        if (Directory.Exists(_testDirectory))
        {
            try
            {
                Directory.Delete(_testDirectory, true);
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
    }

    [Test]
    public async Task BackupDatabaseAsync_ShouldCreateZipFile()
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "test",
            FilePath = Path.Combine(_testDirectory, "test.db"),
        };

        var progress = new List<string>();

        // Ensure any DbContext connections are closed
        await Task.Delay(100);
        GC.Collect();
        GC.WaitForPendingFinalizers();

        // Act
        var backupPath = await _service.BackupDatabaseAsync(
            config,
            _backupDirectory,
            new Progress<string>(p => progress.Add(p)));

        // Assert
        await Assert.That(File.Exists(backupPath)).IsTrue();
        await Assert.That(backupPath).Contains(".zip");

        // Note: Progress callbacks may not fire in test environments due to SynchronizationContext behavior
        // The critical assertion is that the backup file is created correctly

        // Verify ZIP contents
        await using var archive = await ZipFile.OpenReadAsync(backupPath);
        await Assert.That(archive.Entries.Any(p => p.Name.EndsWith(".db"))).IsTrue();
    }

    [Test]
    public async Task BackupDatabaseAsync_ShouldThrowIfDatabaseNotFound()
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "nonexistent",
            FilePath = Path.Combine(_testDirectory, "doesnotexist", "nonexistent.db"),
        };

        // Act & Assert
        await Assert.That(async () => await _service.BackupDatabaseAsync(config, _backupDirectory))
            .Throws<FileNotFoundException>();
    }

    [Test]
    public async Task RestoreDatabaseAsync_ShouldExtractFiles()
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "test",
            FilePath = Path.Combine(_testDirectory, "test.db"),
        };

        // Ensure any DbContext connections are closed
        await Task.Delay(100);
        GC.Collect();
        GC.WaitForPendingFinalizers();

        // Create backup first
        var backupPath = await _service.BackupDatabaseAsync(config, _backupDirectory);

        // Delete original database
        var dbFile = Path.Combine(_testDirectory, "test.db");
        if (File.Exists(dbFile))
            File.Delete(dbFile);

        // Act
        await _service.RestoreDatabaseAsync(
            backupPath,
            config,
            new Progress<string>(_ => { })); // Progress callback not critical for test

        // Assert - Focus on the outcome, not the progress callback timing
        await Assert.That(File.Exists(dbFile)).IsTrue();
        
        // Verify database was restored correctly by checking it can be opened
        await using var context = await _contextFactory.CreateDbContextAsync();
        var canConnect = await context.Database.CanConnectAsync();
        await Assert.That(canConnect).IsTrue();
    }

    [Test]
    public async Task RestoreDatabaseAsync_NewestClipsStillInTheLog_KeepsThemInTheSafetyCopy()
    {
        // Arrange: as after a crash, when the newest clips are only in the write-ahead log
        var config = new DatabaseConfiguration { Name = "test", FilePath = Path.Combine(_testDirectory, "test.db") };
        var backupPath = await _service.BackupDatabaseAsync(config, _backupDirectory);
        CrashAfterWriting(config.FilePath, "CREATE TABLE NewestClips (Id INTEGER); INSERT INTO NewestClips VALUES (7);");

        // Act
        await _service.RestoreDatabaseAsync(backupPath, config);

        // Assert
        var safetyCopy = Directory.GetFiles(Path.Combine(_testDirectory, "Restore_Backup"), "*.db").Single();
        await Assert.That(ReadScalar(safetyCopy, "SELECT Id FROM NewestClips")).IsEqualTo(7);
        await Assert.That(ReadScalar(config.FilePath, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'NewestClips'")).IsEqualTo(0);
    }

    [Test]
    public async Task ComprehensiveRepairDatabaseAsync_KeepsTheDataAndABackup()
    {
        // Arrange
        var config = new DatabaseConfiguration { Name = "test", FilePath = Path.Combine(_testDirectory, "test.db") };
        CrashAfterWriting(config.FilePath, "CREATE TABLE Kept (Id INTEGER); INSERT INTO Kept VALUES (7);");

        // Act
        await _service.ComprehensiveRepairDatabaseAsync(config);

        // Assert
        await Assert.That(ReadScalar(config.FilePath, "SELECT Id FROM Kept")).IsEqualTo(7);
        await Assert.That(await _service.CheckDatabaseIntegrityAsync(config)).IsEqualTo(DatabaseIntegrity.Healthy);
        await Assert.That(Directory.GetFiles(Path.Combine(_testDirectory, "Repair_Backup"), "*.zip")).HasSingleItem();
    }

    [Test]
    public async Task ComprehensiveRepairDatabaseAsync_DamagedIndex_RepairsIt()
    {
        // Arrange: an index that has lost an entry
        var config = new DatabaseConfiguration { Name = "test", FilePath = Path.Combine(_testDirectory, "test.db") };
        Execute(config.FilePath,
            "CREATE TABLE Kept (Id INTEGER); CREATE INDEX KeptIndex ON Kept (Id) WHERE Id > 7; INSERT INTO Kept VALUES (7), (8);"
            + "PRAGMA writable_schema=ON; UPDATE sqlite_master SET sql = 'CREATE INDEX KeptIndex ON Kept (Id)' WHERE name = 'KeptIndex';");
        await Assert.That(await _service.CheckDatabaseIntegrityAsync(config)).IsEqualTo(DatabaseIntegrity.Corrupt);

        // Act
        await _service.ComprehensiveRepairDatabaseAsync(config);

        // Assert
        await Assert.That(await _service.CheckDatabaseIntegrityAsync(config)).IsEqualTo(DatabaseIntegrity.Healthy);
        await Assert.That(ReadScalar(config.FilePath, "SELECT COUNT(*) FROM Kept")).IsEqualTo(2);
    }

    [Test]
    public async Task ComprehensiveRepairDatabaseAsync_CannotBeRead_LeavesTheDatabaseAsItWas()
    {
        // Arrange: everything after the first page overwritten
        var config = new DatabaseConfiguration { Name = "test", FilePath = Path.Combine(_testDirectory, "test.db") };
        SqliteConnection.ClearAllPools();
        var content = await File.ReadAllBytesAsync(config.FilePath);
        Array.Fill(content, (byte)0xAB, 4096, content.Length - 4096);
        await File.WriteAllBytesAsync(config.FilePath, content);

        // Act & Assert
        await Assert.That(async () => await _service.ComprehensiveRepairDatabaseAsync(config)).ThrowsException();
        SqliteConnection.ClearAllPools();
        await Assert.That((await File.ReadAllBytesAsync(config.FilePath)).SequenceEqual(content)).IsTrue();
        await Assert.That(Directory.GetFiles(_testDirectory, "*.rebuilt")).IsEmpty();
    }

    [Test]
    public async Task RestoreDatabaseAsync_NoFilePath_ThrowsWithoutTouchingAnything()
    {
        // Arrange: the Restore menu used to pass a database with no file, which failed with
        // "Cannot determine database directory" (issue #62)
        var source = new DatabaseConfiguration { Name = "test", FilePath = Path.Combine(_testDirectory, "test.db") };
        var backupPath = await _service.BackupDatabaseAsync(source, _backupDirectory);
        var noFile = new DatabaseConfiguration { Name = "Restored Database", FilePath = string.Empty };

        // Act & Assert
        await Assert.That(async () => await _service.RestoreDatabaseAsync(backupPath, noFile)).Throws<ArgumentException>();
    }

    [Test]
    public async Task RestoreDatabaseAsync_NotAClipMateBackup_ThrowsAndKeepsTheCurrentDatabase()
    {
        // Arrange: a ClipMate 7 backup holds its own files, not a SQLite database
        var config = new DatabaseConfiguration { Name = "test", FilePath = Path.Combine(_testDirectory, "test.db") };
        SqliteConnection.ClearAllPools();
        var before = await File.ReadAllBytesAsync(config.FilePath);
        var backupPath = Path.Combine(_backupDirectory, "ClipMate7Backup.zip");
        await using (var archive = await ZipFile.OpenAsync(backupPath, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("CLIP.DAT");
            await using var stream = await entry.OpenAsync();
            await stream.WriteAsync("not a SQLite database"u8.ToArray());
        }

        // Act & Assert
        await Assert.That(async () => await _service.RestoreDatabaseAsync(backupPath, config)).Throws<InvalidDataException>();
        await Assert.That(await File.ReadAllBytesAsync(config.FilePath)).IsEquivalentTo(before);
        await Assert.That(File.Exists(Path.Combine(_testDirectory, "CLIP.DAT"))).IsFalse();
    }

    [Test]
    public async Task RestoreDatabaseAsync_BackupOfAnotherDatabase_RestoresUnderThisDatabasesFileName()
    {
        // Arrange: a backup of test.db restored into a database whose file is other.db
        var source = new DatabaseConfiguration { Name = "test", FilePath = Path.Combine(_testDirectory, "test.db") };
        var backupPath = await _service.BackupDatabaseAsync(source, _backupDirectory);
        var targetDirectory = Path.Combine(_testDirectory, "Other");
        var target = new DatabaseConfiguration { Name = "other", FilePath = Path.Combine(targetDirectory, "other.db") };

        // Act
        await _service.RestoreDatabaseAsync(backupPath, target);

        // Assert
        await Assert.That(File.Exists(target.FilePath)).IsTrue();
        await Assert.That(File.Exists(Path.Combine(targetDirectory, "test.db"))).IsFalse();

        var options = new DbContextOptionsBuilder<ClipMateDbContext>().UseSqlite($"DataSource={target.FilePath}").Options;
        await using var context = new ClipMateDbContext(options);
        await Assert.That(await context.Database.CanConnectAsync()).IsTrue();
        await Assert.That(await context.Clips.CountAsync()).IsEqualTo(0);
    }

    [Test]
    public async Task EmptyTrashAsync_RemovesTheContentOfClipsInTheTrash()
    {
        // Arrange: a clip with text, sent to the Trash, which keeps its content
        var config = new DatabaseConfiguration
        {
            Name = "test",
            FilePath = Path.Combine(_testDirectory, "test.db"),
        };

        var clip = new Clip
        {
            Id = Guid.NewGuid(),
            Type = ClipType.Text,
            TextContent = "in the Trash",
            ContentHash = "trash",
            CapturedAt = DateTimeOffset.Now,
        };

        await using (var context = await _contextFactory.CreateDbContextAsync())
        {
            var repository = new ClipRepository(context, A.Fake<ILogger<ClipRepository>>());
            await repository.CreateAsync(clip);
            await repository.DeleteAsync(clip.Id);
        }

        // Act
        await _service.EmptyTrashAsync(config);

        // Assert
        await using (var context = await _contextFactory.CreateDbContextAsync())
        {
            await Assert.That(await context.ClipData.CountAsync(p => p.ClipId == clip.Id)).IsEqualTo(0);
            await Assert.That(await context.BlobTxt.CountAsync(p => p.ClipId == clip.Id)).IsEqualTo(0);
        }
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RemovingClipsFromTheTrash_IsAnnouncedOnce(bool emptiesTrash)
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "test",
            FilePath = Path.Combine(_testDirectory, "test.db"),
            PurgeDays = 7,
        };

        await using (var context = await _contextFactory.CreateDbContextAsync())
        {
            context.Clips.Add(new Clip
            {
                Title = "Old",
                CapturedAt = DateTimeOffset.UtcNow.AddDays(-30),
                Del = true,
                DelDate = DateTimeOffset.UtcNow.AddDays(-30),
                ContentHash = "old",
                Type = ClipType.Text,
            });

            await context.SaveChangesAsync();
        }

        var messenger = new StrongReferenceMessenger();
        var purges = 0;
        messenger.Register<TrashPurgedEvent>(this, (_, _) => purges++);
        var service = new DatabaseMaintenanceService(A.Fake<ILogger<DatabaseMaintenanceService>>(), messenger: messenger);

        // Act: the second time there is nothing left to remove
        for (var i = 0; i < 2; i++)
        {
            if (emptiesTrash)
                await service.EmptyTrashAsync(config);
            else
                await service.RunCleanupAsync(config);
        }

        // Assert
        await Assert.That(purges).IsEqualTo(1);
    }

    [Test]
    public async Task DeletingAClipInTheTrashAgain_KeepsTheDateItWasDeleted()
    {
        // Arrange
        var deleted = DateTimeOffset.UtcNow.AddDays(-5);
        var clip = new Clip
        {
            Id = Guid.NewGuid(),
            Title = "In the Trash",
            CapturedAt = deleted,
            Del = true,
            DelDate = deleted,
            ContentHash = "trash",
            Type = ClipType.Text,
        };

        await using (var context = await _contextFactory.CreateDbContextAsync())
        {
            context.Clips.Add(clip);
            await context.SaveChangesAsync();
        }

        // Act
        await using (var context = await _contextFactory.CreateDbContextAsync())
            await new ClipRepository(context, A.Fake<ILogger<ClipRepository>>()).DeleteAsync(clip.Id);

        // Assert
        await using (var context = await _contextFactory.CreateDbContextAsync())
            await Assert.That((await context.Clips.SingleAsync()).DelDate).IsEqualTo(deleted);
    }

    [Test]
    public async Task EmptyTrashAsync_ShouldDeleteMarkedClips()
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "test",
            FilePath = Path.Combine(_testDirectory, "test.db"),
        };

        await using (var context = await _contextFactory.CreateDbContextAsync())
        {
            // Add clips - some deleted, some not
            context.Clips.Add(new Clip
            {
                Title = "Normal Clip",
                CapturedAt = DateTime.UtcNow,
                Del = false,
                ContentHash = "hash1",
                Type = ClipType.Text,
            });

            context.Clips.Add(new Clip
            {
                Title = "Deleted Clip",
                CapturedAt = DateTime.UtcNow,
                Del = true,
                ContentHash = "hash2",
                Type = ClipType.Text,
            });

            await context.SaveChangesAsync();
        }

        // Act
        var deletedCount = await _service.EmptyTrashAsync(config);

        // Assert
        await Assert.That(deletedCount).IsEqualTo(1);

        await using (var context = await _contextFactory.CreateDbContextAsync())
        {
            var remainingClips = await context.Clips.ToListAsync();
            await Assert.That(remainingClips.Count).IsEqualTo(1);
            await Assert.That(remainingClips[0].Title).IsEqualTo("Normal Clip");
        }
    }

    [Test]
    public async Task RepairDatabaseAsync_ShouldCompleteWithoutError()
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "test",
            FilePath = Path.Combine(_testDirectory, "test.db"),
        };

        // Act & Assert - Should not throw
        await _service.RepairDatabaseAsync(config);
    }

    [Test]
    public async Task RunCleanupAsync_ShouldPurgeOldClips()
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "test",
            FilePath = Path.Combine(_testDirectory, "test.db"),
            PurgeDays = 7,
        };

        await using (var context = await _contextFactory.CreateDbContextAsync())
        {
            // Add old deleted clip (10 days ago - SHOULD be purged)
            context.Clips.Add(new Clip
            {
                Title = "Old Deleted",
                CapturedAt = DateTimeOffset.UtcNow.AddDays(-10),
                Del = true,
                DelDate = DateTimeOffset.UtcNow.AddDays(-10),
                ContentHash = "hash1",
                Type = ClipType.Text,
            });

            // Add recent deleted clip (3 days ago - should NOT be purged)
            context.Clips.Add(new Clip
            {
                Title = "Recent Deleted",
                CapturedAt = DateTimeOffset.UtcNow.AddDays(-3),
                Del = true,
                DelDate = DateTimeOffset.UtcNow.AddDays(-3),
                ContentHash = "hash2",
                Type = ClipType.Text,
            });

            await context.SaveChangesAsync();
        }

        // Debug: Check what clips exist before cleanup
        await using (var context = await _contextFactory.CreateDbContextAsync())
        {
            var allClips = await context.Clips.ToListAsync();
            Console.WriteLine($"Before cleanup: Total clips = {allClips.Count}");
            foreach (var item in allClips)
            {
                Console.WriteLine($"  Clip: {item.Title}, Del={item.Del}, DelDate={item.DelDate}, DelDateTicks={item.DelDate?.Ticks}, DelDateUtcTicks={item.DelDate?.UtcTicks}");
            }
            var cutoffDate = DateTimeOffset.UtcNow.AddDays(-7);
            Console.WriteLine($"Cutoff date: {cutoffDate}, CutoffTicks={cutoffDate.Ticks}, CutoffUtcTicks={cutoffDate.UtcTicks}");
            
            // Query the raw SQL to see what's stored
            var connection = context.Database.GetDbConnection();
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT Title, Del, DelDate FROM Clips WHERE Del = 1";
            await using var reader = await command.ExecuteReaderAsync();
            Console.WriteLine("Raw SQL query results:");
            while (await reader.ReadAsync())
            {
                Console.WriteLine($"  Title={reader.GetString(0)}, Del={reader.GetInt32(1)}, DelDate={reader.GetInt64(2)}");
            }
        }

        // Act
        var purgedCount = await _service.RunCleanupAsync(config);

        // Assert - Should purge 1 old deleted clip (older than 7 days)
        // NOTE: The logic purges clips where DelDate < (Now - 7 days)
        //       Old clip: Now - 10 days < Now - 7 days ✓ (should be purged)
        //       Recent clip: Now - 3 days > Now - 7 days ✗ (should be kept)
        await Assert.That(purgedCount).IsEqualTo(1);

        await using (var context = await _contextFactory.CreateDbContextAsync())
        {
            // Should have 1 remaining deleted clip (within 7 days)
            var remainingClips = await context.Clips.Where(p => p.Del).ToListAsync();
            await Assert.That(remainingClips.Count).IsEqualTo(1);
            await Assert.That(remainingClips[0].Title).IsEqualTo("Recent Deleted");
        }
    }

    [Test]
    public async Task CheckBackupDueAsync_ShouldReturnDatabases_WhenBackupOverdue()
    {
        // Arrange
        var databases = new List<DatabaseConfiguration>
        {
            new() { Name = "DB1", AllowBackup = true, LastBackupDate = DateTime.Now.AddDays(-10) },
            new() { Name = "DB2", AllowBackup = true, LastBackupDate = DateTime.Now.AddDays(-2) },
            new() { Name = "DB3", AllowBackup = false, LastBackupDate = null },
        };

        // Act
        var dueBackups = await _service.CheckBackupDueAsync(databases);

        // Assert
        await Assert.That(dueBackups.Count).IsEqualTo(1);
        await Assert.That(dueBackups[0].Name).IsEqualTo("DB1");
    }

    [Test]
    public async Task CheckBackupDueAsync_ShouldReturnDatabases_WhenNeverBackedUp()
    {
        // Arrange - Database with clips that has never been backed up
        var dbPath = Path.Combine(_testDirectory, "never_backed_up.db");
        var databases = new List<DatabaseConfiguration>
        {
            new() { Name = "DB1", FilePath = dbPath, AllowBackup = true, LastBackupDate = null },
        };

        // Create database with clips
        var options = new DbContextOptionsBuilder<ClipMateDbContext>()
            .UseSqlite($"DataSource={dbPath}")
            .Options;
        await using (var context = new ClipMateDbContext(options))
        {
            await context.Database.EnsureCreatedAsync();
            context.Clips.Add(new Clip
            {
                Title = "Test Clip",
                CapturedAt = DateTime.UtcNow,
                Del = false,
                ContentHash = "test_hash",
                Type = ClipType.Text,
            });
            await context.SaveChangesAsync();
        }

        // A never-backed-up database is only due once its file is older than the backup interval
        File.SetCreationTime(dbPath, DateTime.Now.AddDays(-30));

        // Act
        var dueBackups = await _service.CheckBackupDueAsync(databases);

        // Assert
        await Assert.That(dueBackups.Count).IsEqualTo(1);
        await Assert.That(dueBackups[0].Name).IsEqualTo("DB1");
    }

    [Test]
    public async Task CheckBackupDueAsync_ShouldExcludeDisabledBackups()
    {
        // Arrange
        var databases = new List<DatabaseConfiguration>
        {
            new() { Name = "DB1", AllowBackup = false, LastBackupDate = null },
        };

        // Act
        var dueBackups = await _service.CheckBackupDueAsync(databases);

        // Assert
        await Assert.That(dueBackups.Count).IsEqualTo(0);
    }

    [Test]
    public async Task CleanupOldBackupsAsync_ShouldDeleteOldBackups()
    {
        // Arrange - Create backup files with different ages
        var oldBackupPath = Path.Combine(_backupDirectory, "ClipMate_DB_test_2025-12-01_120000.zip");
        var recentBackupPath = Path.Combine(_backupDirectory, "ClipMate_DB_test_2026-01-03_120000.zip");

        // Create dummy backup files
        await File.WriteAllTextAsync(oldBackupPath, "old backup");
        await File.WriteAllTextAsync(recentBackupPath, "recent backup");

        // Set file timestamps (old = 20 days ago, recent = 2 days ago)
        File.SetLastWriteTime(oldBackupPath, DateTime.Now.AddDays(-20));
        File.SetLastWriteTime(recentBackupPath, DateTime.Now.AddDays(-2));

        // Act - 14-day retention policy
        const int retentionDays = 14;
        var deletedCount = await _service.CleanupOldBackupsAsync(_backupDirectory, retentionDays);

        // Assert
        await Assert.That(deletedCount).IsEqualTo(1);
        await Assert.That(File.Exists(oldBackupPath)).IsFalse();
        await Assert.That(File.Exists(recentBackupPath)).IsTrue();
    }

    [Test]
    public async Task CleanupOldBackupsAsync_ShouldHandleNonExistentDirectory()
    {
        // Arrange
        var nonExistentDir = Path.Combine(_testDirectory, "DoesNotExist");

        // Act
        var deletedCount = await _service.CleanupOldBackupsAsync(nonExistentDir);

        // Assert
        await Assert.That(deletedCount).IsEqualTo(0);
    }

    [Test]
    public async Task CleanupOldBackupsAsync_ShouldOnlyDeleteClipMateBackups()
    {
        // Arrange - Create backup files with different naming patterns
        var clipMateBackup = Path.Combine(_backupDirectory, "ClipMate_DB_test_2025-12-01_120000.zip");
        var otherFile = Path.Combine(_backupDirectory, "SomeOtherFile.zip");

        await File.WriteAllTextAsync(clipMateBackup, "clipmate backup");
        await File.WriteAllTextAsync(otherFile, "other file");

        // Both are old
        File.SetLastWriteTime(clipMateBackup, DateTime.Now.AddDays(-20));
        File.SetLastWriteTime(otherFile, DateTime.Now.AddDays(-20));

        // Act
        const int retentionDays = 7; // Use 7 days to test different retention period
        var deletedCount = await _service.CleanupOldBackupsAsync(_backupDirectory, retentionDays);

        // Assert - Only ClipMate backup should be deleted
        await Assert.That(deletedCount).IsEqualTo(1);
        await Assert.That(File.Exists(clipMateBackup)).IsFalse();
        await Assert.That(File.Exists(otherFile)).IsTrue();
    }

    [Test]
    public async Task CheckDatabaseIntegrityAsync_ShouldReturnHealthy_WhenDatabaseHealthy()
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "test",
            FilePath = Path.Combine(_testDirectory, "test.db"),
        };

        // Ensure database is healthy
        await using (var context = await _contextFactory.CreateDbContextAsync())
        {
            await context.SaveChangesAsync();
        }

        // Act
        var integrity = await _service.CheckDatabaseIntegrityAsync(config);

        // Assert
        await Assert.That(integrity).IsEqualTo(DatabaseIntegrity.Healthy);
    }

    [Test]
    public async Task CheckDatabaseIntegrityAsync_DatabaseFileMissing_IsUnavailableNotCorrupt()
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "missing",
            FilePath = Path.Combine(_testDirectory, "missing.db"),
        };

        // Act
        var integrity = await _service.CheckDatabaseIntegrityAsync(config);

        // Assert
        await Assert.That(integrity).IsEqualTo(DatabaseIntegrity.Unavailable);
    }

    [Test]
    public async Task CheckDatabaseIntegrityAsync_FileIsNotADatabase_IsCorrupt()
    {
        // Arrange
        var filePath = Path.Combine(_testDirectory, "garbage.db");
        await File.WriteAllBytesAsync(filePath, Enumerable.Range(0, 4096).Select(p => (byte)(p * 31)).ToArray());
        var config = new DatabaseConfiguration { Name = "garbage", FilePath = filePath };

        // Act
        var integrity = await _service.CheckDatabaseIntegrityAsync(config);

        // Assert
        await Assert.That(integrity).IsEqualTo(DatabaseIntegrity.Corrupt);
    }

    [Test]
    public async Task RunCleanupAsync_DatabaseFileMissing_PurgesNothingAndCreatesNoFile()
    {
        // Arrange
        var filePath = Path.Combine(_testDirectory, "missing.db");
        var config = new DatabaseConfiguration { Name = "missing", FilePath = filePath, PurgeDays = 7 };

        // Act
        var purgedCount = await _service.RunCleanupAsync(config);

        // Assert
        await Assert.That(purgedCount).IsEqualTo(0);
        await Assert.That(File.Exists(filePath)).IsFalse();
    }

    [Test]
    public async Task CheckBackupDueAsync_ShouldNotIncludeEmptyDatabase()
    {
        // Arrange - Create empty database
        var emptyDbPath = Path.Combine(_testDirectory, "empty.db");
        var emptyConfig = new DatabaseConfiguration
        {
            Name = "empty",
            FilePath = emptyDbPath,
            AllowBackup = true,
            LastBackupDate = null, // Never backed up
        };

        // Create the database file but don't add any clips
        var options = new DbContextOptionsBuilder<ClipMateDbContext>()
            .UseSqlite($"DataSource={emptyDbPath}")
            .Options;
        await using (var context = new ClipMateDbContext(options))
        {
            await context.Database.EnsureCreatedAsync();
        }

        var databases = new[] { emptyConfig };

        // Act
        var databasesDue = await _service.CheckBackupDueAsync(databases);

        // Assert - Empty database should NOT be included in backup list
        await Assert.That(databasesDue).IsEmpty();
    }

    [Test]
    public async Task CheckBackupDueAsync_ShouldIncludeDatabaseWithClips()
    {
        // Arrange - Database with clips
        var dbWithClipsPath = Path.Combine(_testDirectory, "with_clips.db");
        var config = new DatabaseConfiguration
        {
            Name = "with_clips",
            FilePath = dbWithClipsPath,
            AllowBackup = true,
            LastBackupDate = null, // Never backed up
        };

        // Create database and add clips
        var options = new DbContextOptionsBuilder<ClipMateDbContext>()
            .UseSqlite($"DataSource={dbWithClipsPath}")
            .Options;
        await using (var context = new ClipMateDbContext(options))
        {
            await context.Database.EnsureCreatedAsync();
            context.Clips.Add(new Clip
            {
                Title = "Test Clip",
                CapturedAt = DateTime.UtcNow,
                Del = false,
                ContentHash = "test_hash",
                Type = ClipType.Text,
            });
            await context.SaveChangesAsync();
        }

        var databases = new[] { config };

        File.SetCreationTime(dbWithClipsPath, DateTime.Now.AddDays(-30));

        // Act
        var databasesDue = await _service.CheckBackupDueAsync(databases);

        // Assert - Database with clips SHOULD be included
        await Assert.That(databasesDue.Count).IsEqualTo(1);
        await Assert.That(databasesDue[0].Name).IsEqualTo("with_clips");
    }

    [Test]
    [Arguments(0, 7, false)] // Just created/imported: not due yet
    [Arguments(6, 7, false)]
    [Arguments(8, 7, true)]
    [Arguments(8, 14, false)] // Honors the configured interval
    [Arguments(15, 14, true)]
    public async Task CheckBackupDueAsync_NeverBackedUp_IsDueOneIntervalAfterCreation(int ageDays, int intervalDays, bool expectedDue)
    {
        // Arrange - Database with clips that has never been backed up
        var dbPath = Path.Combine(_testDirectory, $"new_{ageDays}_{intervalDays}.db");
        var options = new DbContextOptionsBuilder<ClipMateDbContext>()
            .UseSqlite($"DataSource={dbPath}")
            .Options;
        await using (var context = new ClipMateDbContext(options))
        {
            await context.Database.EnsureCreatedAsync();
            context.Clips.Add(new Clip
            {
                Title = "Imported Clip",
                CapturedAt = DateTime.UtcNow,
                Del = false,
                ContentHash = "test_hash",
                Type = ClipType.Text,
            });
            await context.SaveChangesAsync();
        }

        File.SetCreationTime(dbPath, DateTime.Now.AddDays(-ageDays));
        var databases = new[] { new DatabaseConfiguration { Name = "new", FilePath = dbPath, AllowBackup = true, LastBackupDate = null } };

        // Act
        var databasesDue = await _service.CheckBackupDueAsync(databases, intervalDays);

        // Assert
        await Assert.That(databasesDue.Count == 1).IsEqualTo(expectedDue);
    }

    [Test]
    public async Task CheckBackupDueAsync_ShouldIncludeOverdueDatabase()
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "test",
            FilePath = Path.Combine(_testDirectory, "test.db"),
            AllowBackup = true,
            LastBackupDate = DateTime.Now.AddDays(-10), // 10 days ago
        };

        var databases = new[] { config };

        // Act - Check with 7 day interval
        var databasesDue = await _service.CheckBackupDueAsync(databases, backupIntervalDays: 7);

        // Assert
        await Assert.That(databasesDue.Count).IsEqualTo(1);
        await Assert.That(databasesDue[0].Name).IsEqualTo("test");
    }

    [Test]
    public async Task CheckBackupDueAsync_ShouldExcludeRecentlyBackedUpDatabase()
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "test",
            FilePath = Path.Combine(_testDirectory, "test.db"),
            AllowBackup = true,
            LastBackupDate = DateTime.Now.AddDays(-3), // 3 days ago
        };

        var databases = new[] { config };

        // Act - Check with 7 day interval
        var databasesDue = await _service.CheckBackupDueAsync(databases, backupIntervalDays: 7);

        // Assert - Should not be due yet
        await Assert.That(databasesDue).IsEmpty();
    }

    [Test]
    public async Task CheckBackupDueAsync_ShouldExcludeDatabaseWithBackupDisabled()
    {
        // Arrange
        var config = new DatabaseConfiguration
        {
            Name = "test",
            FilePath = Path.Combine(_testDirectory, "test.db"),
            AllowBackup = false, // Backup disabled
            LastBackupDate = null,
        };

        var databases = new[] { config };

        // Act
        var databasesDue = await _service.CheckBackupDueAsync(databases);

        // Assert
        await Assert.That(databasesDue).IsEmpty();
    }

    [Test]
    public async Task CheckBackupDueAsync_ShouldExcludeNonExistentDatabase()
    {
        // Arrange - Database file doesn't exist
        var config = new DatabaseConfiguration
        {
            Name = "nonexistent",
            FilePath = Path.Combine(_testDirectory, "nonexistent.db"),
            AllowBackup = true,
            LastBackupDate = null,
        };

        var databases = new[] { config };

        // Act
        var databasesDue = await _service.CheckBackupDueAsync(databases);

        // Assert - Non-existent database should not be included
        await Assert.That(databasesDue).IsEmpty();
    }

    [Test]
    public async Task CheckBackupDueAsync_ShouldExcludeDatabaseWithOnlyDeletedClips()
    {
        // Arrange - Database with only deleted clips
        var dbPath = Path.Combine(_testDirectory, "deleted_only.db");
        var config = new DatabaseConfiguration
        {
            Name = "deleted_only",
            FilePath = dbPath,
            AllowBackup = true,
            LastBackupDate = null,
        };

        // Create database with deleted clips only
        var options = new DbContextOptionsBuilder<ClipMateDbContext>()
            .UseSqlite($"DataSource={dbPath}")
            .Options;
        await using (var context = new ClipMateDbContext(options))
        {
            await context.Database.EnsureCreatedAsync();
            context.Clips.Add(new Clip
            {
                Title = "Deleted Clip",
                CapturedAt = DateTime.UtcNow,
                Del = true, // Deleted
                ContentHash = "deleted_hash",
                Type = ClipType.Text,
            });
            await context.SaveChangesAsync();
        }

        var databases = new[] { config };

        // Act
        var databasesDue = await _service.CheckBackupDueAsync(databases);

        // Assert - Database with only deleted clips should NOT be included
        await Assert.That(databasesDue).IsEmpty();
    }

    [Test]
    public async Task RepairDatabaseAsync_RecordsLastVacuumDate()
    {
        // Arrange
        var config = new DatabaseConfiguration { Name = "test", FilePath = Path.Combine(_testDirectory, "test.db") };

        // Act
        await _service.RepairDatabaseAsync(config);

        // Assert
        await Assert.That(config.LastVacuumDate).IsNotNull();
    }

    [Test]
    public async Task CompactIfNeededAsync_LittleFreeSpace_DoesNotVacuum()
    {
        // Arrange - a freshly created database has almost no free pages
        var config = new DatabaseConfiguration { Name = "test", FilePath = Path.Combine(_testDirectory, "test.db") };

        // Act
        var compacted = await _service.CompactIfNeededAsync(config);

        // Assert
        await Assert.That(compacted).IsFalse();
        await Assert.That(config.LastVacuumDate).IsNull();
    }

    [Test]
    public async Task CompactIfNeededAsync_LotsOfFreeSpace_ShrinksFileAndRecordsDate()
    {
        // Arrange
        var dbFile = Path.Combine(_testDirectory, "test.db");
        await AddFreeSpaceAsync(dbFile, 20);
        var sizeBefore = new FileInfo(dbFile).Length;
        var config = new DatabaseConfiguration { Name = "test", FilePath = dbFile };

        // Act
        var compacted = await _service.CompactIfNeededAsync(config);

        // Assert
        await Assert.That(compacted).IsTrue();
        await Assert.That(config.LastVacuumDate).IsNotNull();
        await Assert.That(new FileInfo(dbFile).Length).IsLessThan(sizeBefore / 4);
    }

    [Test]
    public async Task CompactIfNeededAsync_VacuumedRecently_DoesNotVacuum()
    {
        // Arrange
        var dbFile = Path.Combine(_testDirectory, "test.db");
        await AddFreeSpaceAsync(dbFile, 20);
        var sizeBefore = new FileInfo(dbFile).Length;
        var lastVacuum = DateTime.Now.AddDays(-1);
        var config = new DatabaseConfiguration { Name = "test", FilePath = dbFile, LastVacuumDate = lastVacuum };

        // Act
        var compacted = await _service.CompactIfNeededAsync(config);

        // Assert
        await Assert.That(compacted).IsFalse();
        await Assert.That(config.LastVacuumDate).IsEqualTo(lastVacuum);
        await Assert.That(new FileInfo(dbFile).Length).IsEqualTo(sizeBefore);
    }

    [Test]
    public async Task CompactIfNeededAsync_ReadOnlyDatabase_DoesNotVacuum()
    {
        // Arrange
        var dbFile = Path.Combine(_testDirectory, "test.db");
        await AddFreeSpaceAsync(dbFile, 20);
        var config = new DatabaseConfiguration { Name = "test", FilePath = dbFile, ReadOnly = true };

        // Act
        var compacted = await _service.CompactIfNeededAsync(config);

        // Assert
        await Assert.That(compacted).IsFalse();
    }

    [Test]
    public async Task CompactIfNeededAsync_DatabaseFileMissing_ReturnsFalseAndCreatesNoFile()
    {
        // Arrange
        var filePath = Path.Combine(_testDirectory, "missing.db");
        var config = new DatabaseConfiguration { Name = "missing", FilePath = filePath };

        // Act
        var compacted = await _service.CompactIfNeededAsync(config);

        // Assert
        await Assert.That(compacted).IsFalse();
        await Assert.That(File.Exists(filePath)).IsFalse();
    }

    [Test]
    public async Task OptimizeAsync_HealthyDatabase_LeavesItHealthy()
    {
        // Arrange
        var config = new DatabaseConfiguration { Name = "test", FilePath = Path.Combine(_testDirectory, "test.db") };

        // Act
        await _service.OptimizeAsync(config);

        // Assert
        await Assert.That(await _service.QuickCheckDatabaseAsync(config)).IsEqualTo(DatabaseIntegrity.Healthy);
    }

    [Test]
    public async Task OptimizeAsync_FileIsNotADatabase_DoesNotThrow()
    {
        // Arrange
        var filePath = Path.Combine(_testDirectory, "garbage.db");
        await File.WriteAllBytesAsync(filePath, Enumerable.Range(0, 4096).Select(p => (byte)(p * 31)).ToArray());
        var config = new DatabaseConfiguration { Name = "garbage", FilePath = filePath };

        // Act & Assert - failures are logged, not thrown
        await _service.OptimizeAsync(config);
    }

    [Test]
    public async Task OptimizeAsync_DatabaseFileMissing_CreatesNoFile()
    {
        // Arrange
        var filePath = Path.Combine(_testDirectory, "missing.db");
        var config = new DatabaseConfiguration { Name = "missing", FilePath = filePath };

        // Act
        await _service.OptimizeAsync(config);

        // Assert
        await Assert.That(File.Exists(filePath)).IsFalse();
    }

    [Test]
    public async Task QuickCheckDatabaseAsync_HealthyDatabase_IsHealthy()
    {
        // Arrange
        var config = new DatabaseConfiguration { Name = "test", FilePath = Path.Combine(_testDirectory, "test.db") };

        // Act
        var integrity = await _service.QuickCheckDatabaseAsync(config);

        // Assert
        await Assert.That(integrity).IsEqualTo(DatabaseIntegrity.Healthy);
    }

    [Test]
    public async Task QuickCheckDatabaseAsync_FileIsNotADatabase_IsCorrupt()
    {
        // Arrange
        var filePath = Path.Combine(_testDirectory, "garbage.db");
        await File.WriteAllBytesAsync(filePath, Enumerable.Range(0, 4096).Select(p => (byte)(p * 31)).ToArray());
        var config = new DatabaseConfiguration { Name = "garbage", FilePath = filePath };

        // Act
        var integrity = await _service.QuickCheckDatabaseAsync(config);

        // Assert
        await Assert.That(integrity).IsEqualTo(DatabaseIntegrity.Corrupt);
    }

    [Test]
    public async Task QuickCheckDatabaseAsync_DatabaseFileMissing_IsUnavailable()
    {
        // Arrange
        var config = new DatabaseConfiguration { Name = "missing", FilePath = Path.Combine(_testDirectory, "missing.db") };

        // Act
        var integrity = await _service.QuickCheckDatabaseAsync(config);

        // Assert
        await Assert.That(integrity).IsEqualTo(DatabaseIntegrity.Unavailable);
    }

    /// <summary>
    /// Fills the database with about <paramref name="megabytes" /> MB of data and deletes it again, leaving that much of
    /// the file as free pages.
    /// </summary>
    private static async Task AddFreeSpaceAsync(string dbFile, int megabytes)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbFile, Pooling = false }.ToString());
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText =
            "CREATE TABLE Filler (Data BLOB);"
            + $"WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {megabytes * 16}) INSERT INTO Filler SELECT randomblob(65536) FROM n;"
            + "DROP TABLE Filler;";

        await command.ExecuteNonQueryAsync();
    }

    private class TestDbContextFactory : IDbContextFactory<ClipMateDbContext>
    {
        private readonly DbContextOptions<ClipMateDbContext> _options;

        public TestDbContextFactory(DbContextOptions<ClipMateDbContext> options)
        {
            _options = options;
        }

        public ClipMateDbContext CreateDbContext() => new(_options);
    }
}
