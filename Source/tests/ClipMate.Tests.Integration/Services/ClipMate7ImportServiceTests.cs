using System.Buffers.Binary;
using System.Text;
using ClipMate.Core.Constants;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Models.Import;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Core.ValueObjects;
using ClipMate.Data;
using ClipMate.Data.Legacy.Dbisam;
using ClipMate.Data.Services;
using ClipMate.Platform.Services;
using FakeItEasy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClipMate.Tests.Integration.Services;

/// <summary>
/// Integration tests for the ClipMate 7 (DBISAM) reader and importer.
/// The fixture is the stock ClipMate 7 database: 5 sample clips, 4 regular and 8 virtual collections, 1 shortcut.
/// </summary>
[NotInParallel]
public class ClipMate7ImportServiceTests
{
    private static readonly Guid _welcomeClipId = Guid.Parse("56DF8FED-5E03-4533-B769-6CA26C22A6CC");
    private static readonly Guid _htmlClipId = Guid.Parse("F6B8F72A-B671-445C-A9FB-198D4EE336DB");
    private static readonly Guid _macroClipId = Guid.Parse("897CE1B4-7400-4BA4-9568-B705DB4BA9B5");
    private static readonly Guid _passwordDemoClipId = Guid.Parse("6138B5B6-5FBC-4C3E-84F1-9E7369DECBEB");
    private static readonly Guid _inboxId = Guid.Parse("E21B62F2-4CFA-4913-9B79-4F955F4F202D");
    private static readonly Guid _samplesId = Guid.Parse("253CB828-DF18-4833-ACF8-304DF0511122");

    private static string FixtureFolder => Path.Combine(AppContext.BaseDirectory, "Fixtures", "ClipMate7");

    private string _targetPath = null!;

    [Before(Test)]
    public void Setup() => _targetPath = Path.Combine(Path.GetTempPath(), $"cm7import_{Guid.NewGuid():N}.db");

    [After(Test)]
    public void Cleanup()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_targetPath))
            File.Delete(_targetPath);
    }

    private static ClipMate7ImportService CreateService(ClipMateConfiguration? configuration = null, int computerCodePage = 1252)
    {
        var configurationService = A.Fake<IConfigurationService>();
        A.CallTo(() => configurationService.Configuration).Returns(configuration ?? new ClipMateConfiguration());

        return new ClipMate7ImportService(new SetupService(A.Fake<ILogger<SetupService>>()), new AesEncryptionService(), configurationService,
            A.Fake<ILogger<ClipMate7ImportService>>(), CodePagesEncodingProvider.Instance.GetEncoding(computerCodePage));
    }

    private ClipMateDbContext CreateTargetContext() =>
        new(new DbContextOptionsBuilder<ClipMateDbContext>().UseSqlite($"Data Source={_targetPath}").Options);

    private async Task CreateEmptyTargetAsync()
    {
        await using var context = CreateTargetContext();
        await context.Database.EnsureCreatedAsync();
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_IntoAReadOnlyDatabase_IsRefused()
    {
        // Arrange
        await CreateEmptyTargetAsync();
        var configuration = new ClipMateConfiguration
        {
            Databases = { ["db_archive"] = new DatabaseConfiguration { Name = "Archive", FilePath = _targetPath, ReadOnly = true } },
        };

        // Act & Assert
        await Assert.That(async () => await CreateService(configuration).ImportAsync(new ClipMate7ImportOptions
        {
            SourceFolder = FixtureFolder,
            TargetDatabasePath = _targetPath,
        })).Throws<InvalidOperationException>();

        await using var context = CreateTargetContext();
        await Assert.That(await context.Clips.AnyAsync()).IsFalse();
    }

    // ==================== DBISAM reader ====================

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task DbisamTable_ClipTable_ParsesSchemaAndRecordCount()
    {
        using var table = DbisamTable.Open(FixtureFolder, "clip");

        string[] expected =
        [
            "ID", "COLLECTION_ID", "TITLE", "CREATOR", "TIMESTAMP", "SORTKEY", "SOURCEURL", "CUSTOMTITLE", "LOCALE",
            "WRAPCHECK", "ENCRYPTED", "ICONS", "DEL", "SIZE", "DELDATE", "USER_ID", "CHECKSUM", "VIEWTAB", "MACRO",
            "CLIP_GUID", "COLL_GUID", "LASTMODIFIED",
        ];

        await Assert.That(table.Fields.Select(p => p.Name)).IsEquivalentTo(expected);
        await Assert.That(table.ActiveRecordCount).IsEqualTo(5);
        await Assert.That(table.ReadRecords().Count()).IsEqualTo(5);
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task DbisamTable_FirstClipRecord_DecodesAllFieldTypes()
    {
        using var table = DbisamTable.Open(FixtureFolder, "clip");
        var record = table.ReadRecords().First();

        await Assert.That(record.GetInt32("ID")).IsEqualTo(1);
        await Assert.That(record.GetString("TITLE")).IsEqualTo("Welcome to ClipMate 7! (Sample Clip)");
        await Assert.That(record.GetGuid("CLIP_GUID")).IsEqualTo(_welcomeClipId);
        await Assert.That(record.GetInt32("SORTKEY")).IsEqualTo(100);
        await Assert.That(record.GetBoolean("ENCRYPTED")).IsFalse();
        await Assert.That(record.GetDateTime("TIMESTAMP")).IsEqualTo(new DateTime(2025, 12, 14, 14, 13, 44, 937, DateTimeKind.Local));
        await Assert.That(record.GetString("NOT_A_FIELD")).IsNull();
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task DbisamTable_MultiBlockMemo_ReadsWholeBlob()
    {
        using var table = DbisamTable.Open(FixtureFolder, "blobtxt");
        var record = table.ReadRecords().Single(p => p.GetInt32("CLIPDATA_ID") == 1);

        var data = record.GetBlob("DATA");

        // 561 bytes spans three 256-byte blocks
        await Assert.That(data.Length).IsEqualTo(561);
        await Assert.That(DbisamTable.Ansi.GetString(data)).StartsWith("Welcome to ClipMate 7!");
        await Assert.That(DbisamTable.Ansi.GetString(data).TrimEnd()).EndsWith("http://www.thornsoft.com");
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task DbisamTable_NonDbisamFile_ThrowsFormatException()
    {
        var folder = Directory.CreateTempSubdirectory("cm7bad").FullName;
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, "clip.dat"), new byte[0x400]);

            await Assert.That(() => DbisamTable.Open(folder, "clip")).Throws<DbisamFormatException>();
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // ==================== Import service ====================

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task AnalyzeAsync_Fixture_ReportsCounts()
    {
        var preview = await CreateService().AnalyzeAsync(FixtureFolder);

        await Assert.That(preview.ClipCount).IsEqualTo(5);
        await Assert.That(preview.CollectionCount).IsEqualTo(12);
        await Assert.That(preview.FormatCount).IsEqualTo(6);
        await Assert.That(preview.ShortcutCount).IsEqualTo(1);
        await Assert.That(preview.EncryptedClipCount).IsEqualTo(0);
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task AnalyzeAsync_FolderWithoutDatabase_Throws()
    {
        var service = CreateService();
        var folder = Directory.CreateTempSubdirectory("cm7empty").FullName;
        try
        {
            await Assert.That(service.IsClipMate7Database(folder)).IsFalse();
            await Assert.That(async () => await service.AnalyzeAsync(folder)).Throws<InvalidOperationException>();
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_IntoEmptyDatabase_ImportsClipsCollectionsAndShortcuts()
    {
        await CreateEmptyTargetAsync();

        var result = await CreateService().ImportAsync(new ClipMate7ImportOptions
        {
            SourceFolder = FixtureFolder,
            TargetDatabasePath = _targetPath,
        });

        await Assert.That(result.ClipsImported).IsEqualTo(5);
        await Assert.That(result.CollectionsImported).IsEqualTo(4); // InBox, Safe, Overflow, Samples
        await Assert.That(result.VirtualCollectionsSkipped).IsEqualTo(8);
        await Assert.That(result.ShortcutsImported).IsEqualTo(1);
        await Assert.That(result.UnsupportedFormatsSkipped).IsEqualTo(0);

        await using var context = CreateTargetContext();

        var welcome = await context.Clips.SingleAsync(p => p.Id == _welcomeClipId);
        await Assert.That(welcome.Title).IsEqualTo("Welcome to ClipMate 7! (Sample Clip)");
        await Assert.That(welcome.CollectionId).IsEqualTo(_inboxId);
        await Assert.That(welcome.SortKey).IsEqualTo(100);
        await Assert.That(welcome.Type).IsEqualTo(ClipType.Text);
        await Assert.That(welcome.ContentHash).IsNotEmpty();

        var welcomeText = await context.BlobTxt.SingleAsync(p => p.ClipId == _welcomeClipId);
        await Assert.That(welcomeText.Data).StartsWith("Welcome to ClipMate 7!");

        var html = await context.Clips.SingleAsync(p => p.Id == _htmlClipId);
        await Assert.That(html.Type).IsEqualTo(ClipType.Html);
        await Assert.That(html.CollectionId).IsEqualTo(_samplesId);

        var htmlFormat = await context.ClipData.SingleAsync(p => p.ClipId == _htmlClipId && p.Format == Formats.Html.Code);
        var htmlBlob = await context.BlobTxt.SingleAsync(p => p.ClipDataId == htmlFormat.Id);
        await Assert.That(htmlBlob.Data).StartsWith("Version:0.9");
        await Assert.That(htmlBlob.Data).DoesNotEndWith("\0");

        var macro = await context.Clips.SingleAsync(p => p.Id == _macroClipId);
        await Assert.That(macro.Macro).IsTrue();

        var shortcut = await context.Shortcuts.SingleAsync();
        await Assert.That(shortcut.Nickname).IsEqualTo(".s.welcome");
        await Assert.That(shortcut.ClipId).IsEqualTo(_welcomeClipId);

        var samples = await context.Collections.SingleAsync(p => p.Id == _samplesId);
        await Assert.That(samples.LmType).IsEqualTo(CollectionLmType.Normal);
        await Assert.That(samples.PurgePolicy).IsEqualTo(PurgePolicy.Never); // LMTYPE 2, whatever its RETENTIONLIMIT says
        var inbox = await context.Collections.SingleAsync(p => p.Id == _inboxId);
        await Assert.That(inbox.RetentionLimit).IsEqualTo(200);
        await Assert.That(await context.Collections.AnyAsync(p => p.Title == "Virtual")).IsFalse(); // It only held virtual collections
        await Assert.That(await context.Collections.AnyAsync(p => p.LmType == CollectionLmType.Virtual)).IsFalse();
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_NewDatabase_MatchesDefaultCollectionsInsteadOfDuplicating()
    {
        var result = await CreateService().ImportAsync(new ClipMate7ImportOptions
        {
            SourceFolder = FixtureFolder,
            TargetDatabasePath = _targetPath,
            CreateNewDatabase = true,
        });

        // The default database already holds the ClipMate 7 sample clips (same GUIDs), and the fixture's
        // "Safe" (different GUID) is matched to the default "Safe" by title.
        await Assert.That(result.CollectionsImported).IsEqualTo(0);
        await Assert.That(result.DuplicateClipsSkipped).IsEqualTo(5);

        await using var context = CreateTargetContext();
        await Assert.That(await context.Collections.CountAsync(p => p.Title == "Safe")).IsEqualTo(1);
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_Twice_SecondImportAddsNothing()
    {
        await CreateEmptyTargetAsync();
        var configuration = new ClipMateConfiguration();
        var service = CreateService(configuration);
        var options = new ClipMate7ImportOptions { SourceFolder = FixtureFolder, TargetDatabasePath = _targetPath };

        var started = DateTime.Now;
        await service.ImportAsync(options);
        await Assert.That(configuration.Export.DateLastImport).IsNotNull();
        await Assert.That(configuration.Export.DateLastImport!.Value).IsGreaterThanOrEqualTo(started);
        var second = await service.ImportAsync(options);

        await Assert.That(second.ClipsImported).IsEqualTo(0);
        await Assert.That(second.CollectionsImported).IsEqualTo(0);
        await Assert.That(second.ShortcutsImported).IsEqualTo(0);
        await Assert.That(second.DuplicateClipsSkipped).IsEqualTo(5);

        await using var context = CreateTargetContext();
        await Assert.That(await context.Clips.CountAsync()).IsEqualTo(5);
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_NewDatabaseCancelled_RemovesDatabaseFile()
    {
        using var cts = new CancellationTokenSource();
        var options = new ClipMate7ImportOptions
        {
            SourceFolder = FixtureFolder,
            TargetDatabasePath = _targetPath,
            CreateNewDatabase = true,
        };

        // Cancel once the database has been created and the import itself has started
        await Assert.That(async () => await CreateService().ImportAsync(options, p =>
            {
                if (p.Message.StartsWith("Importing collections", StringComparison.Ordinal))
                    cts.Cancel();
            }, cts.Token))
            .Throws<OperationCanceledException>();

        await Assert.That(File.Exists(_targetPath)).IsFalse();
    }

    // ==================== Folders, the Trashcan and purging rules ====================

    /// <summary>
    /// Copies the fixture and turns its Virtual folder's collections into the other kinds ClipMate 7 has: "This Week" a
    /// collection purged after 7 days, "This Month" a folder holding the collection "Everything", and "Since Last Import"
    /// the Trashcan, with the "Demo showing @ symbol" clip (ID 2) in it. "Password Demo" (ID 4) is in "Everything".
    /// </summary>
    private static string CreateFolderFixture()
    {
        var folder = Directory.CreateTempSubdirectory("cm7folders").FullName;
        foreach (var item in Directory.GetFiles(FixtureFolder))
            File.Copy(item, Path.Combine(folder, Path.GetFileName(item)));

        PatchCollection(folder, 7, purgingRule: 1, collectionType: 0, limit: 7);
        PatchCollection(folder, 8, purgingRule: 2, collectionType: 1, limit: 31);
        PatchCollection(folder, 9, purgingRule: 0, collectionType: 0, limit: 50, (8, _monthFolderId));
        PatchCollection(folder, 10, purgingRule: 0, collectionType: 2, limit: 0);
        PatchRecord(folder, "coll", "ID", 7, (record, field) => WriteValue(record, field("SORTCOLUMN"), BitConverter.GetBytes(-4)));
        MoveClip(folder, 2, 10, _trashId);
        MoveClip(folder, 4, 9, _everythingId);
        return folder;
    }

    private static readonly Guid _virtualFolderId = Guid.Parse("A82DA2A6-86AA-4FC6-A660-2543E7FE900D");
    private static readonly Guid _weekId = Guid.Parse("962983D5-9C1D-43FA-9B70-D258F5AE54E6");
    private static readonly Guid _monthFolderId = Guid.Parse("360D9460-6A7F-48C7-9554-D8E8D36FBFE9");
    private static readonly Guid _everythingId = Guid.Parse("36418363-48C2-4B71-8157-2000553ACABC");
    private static readonly Guid _trashId = Guid.Parse("09FB405E-6AC9-4500-9384-F7A801AB231C");

    private static void PatchCollection(string folder, int id, int purgingRule, int collectionType, int limit, (int Id, Guid Guid)? parent = null) =>
        PatchRecord(folder, "coll", "ID", id, (record, field) =>
        {
            WriteValue(record, field("LMTYPE"), BitConverter.GetBytes(purgingRule));
            WriteValue(record, field("LISTTYPE"), BitConverter.GetBytes(collectionType));
            WriteValue(record, field("RETENTIONLIMIT"), BitConverter.GetBytes(limit));
            if (parent is not { } value)
                return;

            WriteValue(record, field("PARENT_ID"), BitConverter.GetBytes(value.Id));
            WriteValue(record, field("PARENT_GUID"), Encoding.ASCII.GetBytes(value.Guid.ToString("B").ToUpperInvariant()));
        });

    private static void MoveClip(string folder, int clipId, int collectionId, Guid collectionGuid) =>
        PatchRecord(folder, "clip", "ID", clipId, (record, field) =>
        {
            WriteValue(record, field("COLLECTION_ID"), BitConverter.GetBytes(collectionId));
            WriteValue(record, field("COLL_GUID"), Encoding.ASCII.GetBytes(collectionGuid.ToString("B").ToUpperInvariant()));
        });

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_FoldersTrashcanAndPurgingRules_KeepTheirClipMate7Meaning()
    {
        // Arrange
        var folder = CreateFolderFixture();
        try
        {
            await CreateEmptyTargetAsync();

            // Act
            var result = await CreateService().ImportAsync(new ClipMate7ImportOptions
            {
                SourceFolder = folder,
                TargetDatabasePath = _targetPath,
            });

            // Assert
            await using var context = CreateTargetContext();
            var collections = await context.Collections.ToDictionaryAsync(p => p.Id);
            await Assert.That(result.CollectionsImported).IsEqualTo(8);
            await Assert.That(result.VirtualCollectionsSkipped).IsEqualTo(3);

            // Sorted by Size, largest first
            await Assert.That(ClipListSort.FromStored(collections[_weekId].SortColumn)).IsEqualTo(new ClipListSort(ClipListColumn.Size, false));

            var parentFolder = collections[_virtualFolderId];
            await Assert.That(parentFolder.LmType).IsEqualTo(CollectionLmType.Folder);
            await Assert.That(parentFolder.ParentId).IsNull();
            await Assert.That(collections[_monthFolderId].LmType).IsEqualTo(CollectionLmType.Folder);
            await Assert.That(collections[_monthFolderId].ParentId).IsEqualTo(_virtualFolderId);

            var week = collections[_weekId];
            await Assert.That(week.IsVirtual).IsFalse();
            await Assert.That(week.ParentId).IsEqualTo(_virtualFolderId);
            await Assert.That(week.MaxAgeDays).IsEqualTo(7);
            await Assert.That(week.RetentionLimit).IsEqualTo(0);
            await Assert.That(week.PurgePolicy).IsEqualTo(PurgePolicy.PurgeByAge);

            var everything = collections[_everythingId];
            await Assert.That(everything.ParentId).IsEqualTo(_monthFolderId);
            await Assert.That(everything.RetentionLimit).IsEqualTo(50);
            await Assert.That((await context.Clips.SingleAsync(p => p.Id == _passwordDemoClipId)).CollectionId).IsEqualTo(_everythingId);

            // The Trashcan is not a collection here: its clips are deleted ones
            await Assert.That(collections.ContainsKey(_trashId)).IsFalse();
            var trashed = await context.Clips.SingleAsync(p => p.Id == _symbolDemoClipId);
            await Assert.That(trashed.Del).IsTrue();
            await Assert.That(trashed.DelDate).IsNotNull();
            await Assert.That(trashed.CollectionId).IsEqualTo(_inboxId);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // ==================== Encrypted clips ====================

    // A clip captured from a real ClipMate 7 database: "webAuthn.js" encrypted with the key "test" (AllowChecksum on)
    private const string _encryptionKey = "test";

    // A second clip encrypted with another key ("orange"), made with the same algorithm as ClipMate 7 for the
    // fixture's "Demo showing @ symbol" clip: salt ":17:08" from its timestamp 11:17:08
    private const string _otherEncryptionKey = "orange";

    private static readonly Guid _symbolDemoClipId = Guid.Parse("D656DC27-ABF7-4C3C-9FC0-35E3D42F7BC6");

    /// <summary>
    /// Copies the fixture and encrypts two of its clips the way ClipMate 7 stores them (ENCRYPTED, CHECKSUM, the
    /// encrypted title and TEXT), each with a different key: "Password Demo" (ID 4, TEXT in CLIPDATA 5) becomes the
    /// clip captured from ClipMate 7 (key "test"), "Demo showing @ symbol" (ID 2, CLIPDATA 2) one with key "orange".
    /// </summary>
    private static string CreateEncryptedFixture()
    {
        var folder = Directory.CreateTempSubdirectory("cm7encrypted").FullName;
        foreach (var item in Directory.GetFiles(FixtureFolder))
            File.Copy(item, Path.Combine(folder, Path.GetFileName(item)));

        EncryptClip(folder, 4, 5, "55.125:OaDZ/o6mCsvmqWk=", -98664153, "OaDZ/o6mCsvmqWk=");
        EncryptClip(folder, 2, 2, ":17:08:rcj6vTOGs0mTZCHDCA==", 2110331028, "msj0vX2R+1WBbj3BXI5VDVTeuhzT");
        return folder;
    }

    private static void EncryptClip(string folder, int clipId, int clipDataId, string encryptedText, int checksum, string encryptedTitle)
    {
        PatchRecord(folder, "clip", "ID", clipId, (record, field) =>
        {
            WriteValue(record, field("ENCRYPTED"), [1, 0]);
            WriteValue(record, field("CHECKSUM"), BitConverter.GetBytes(checksum));
            var title = new byte[field("TITLE").Size];
            Encoding.ASCII.GetBytes(encryptedTitle).CopyTo(title, 0);
            WriteValue(record, field("TITLE"), title);
        });

        WriteText(folder, clipDataId, Encoding.ASCII.GetBytes(encryptedText));
    }

    /// <summary>
    /// Replaces the stored data of a text format.
    /// </summary>
    private static void WriteText(string folder, int clipDataId, byte[] data)
    {
        var firstBlock = 0;
        PatchRecord(folder, "blobtxt", "CLIPDATA_ID", clipDataId, (record, field) =>
            firstBlock = BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(field("DATA").Offset + 1)));

        // The data fits in the BLOB's first block: set its used and total sizes (later blocks are then
        // ignored), then the data
        using var blob = new FileStream(Path.Combine(folder, "blobtxt.blb"), FileMode.Open, FileAccess.ReadWrite);
        var blockSize = ReadHeaderUInt16(Path.Combine(folder, "blobtxt.dat"), 0x33);
        var block = new byte[blockSize];
        blob.Position = 512 + (long)(firstBlock - 1) * blockSize;
        blob.ReadExactly(block);

        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(8), (ushort)data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(14), data.Length);
        block.AsSpan(18).Clear();
        data.CopyTo(block, 18);

        blob.Position = 512 + (long)(firstBlock - 1) * blockSize;
        blob.Write(block);
    }

    /// <summary>
    /// Rewrites the record of a DBISAM table whose integer key field has the given value.
    /// </summary>
    private static void PatchRecord(string folder, string tableName, string keyField, int key, Action<byte[], Func<string, DbisamField>> patch)
    {
        IReadOnlyList<DbisamField> fields;
        using (var table = DbisamTable.Open(folder, tableName))
            fields = table.Fields;

        var path = Path.Combine(folder, tableName + ".dat");
        var recordSize = ReadHeaderUInt16(path, 0x2D);
        var recordsOffset = 0x200 + ReadHeaderUInt16(path, 0x2F) * 768L;
        DbisamField Field(string name) => fields.Single(p => p.Name == name);

        var bytes = File.ReadAllBytes(path);
        for (var offset = recordsOffset; offset + recordSize <= bytes.Length; offset += recordSize)
        {
            var record = bytes.AsSpan((int)offset, recordSize);
            var keyValue = Field(keyField);
            if (record[0] != 0 || record[keyValue.Offset] == 0 || BinaryPrimitives.ReadInt32LittleEndian(record[(keyValue.Offset + 1)..]) != key)
                continue;

            var copy = record.ToArray();
            patch(copy, Field);
            copy.CopyTo(record);
            File.WriteAllBytes(path, bytes);
            return;
        }

        throw new InvalidOperationException($"No {tableName} record with {keyField} = {key}.");
    }

    private static void WriteValue(byte[] record, DbisamField field, byte[] value)
    {
        record[field.Offset] = 1;
        value.CopyTo(record, field.Offset + 1);
    }

    private static int ReadHeaderUInt16(string path, int offset)
    {
        using var stream = File.OpenRead(path);
        var buffer = new byte[2];
        stream.Position = offset;
        stream.ReadExactly(buffer);
        return BinaryPrimitives.ReadUInt16LittleEndian(buffer);
    }

    private static async Task<string> DecryptAsync(string base64, Clip clip, string passphrase)
    {
        using var key = EncryptionKey.FromPassphrase(passphrase);
        var metadata = new EncryptionMetadata(clip.EncryptionSalt!, clip.EncryptionIv ?? string.Empty, clip.EncryptionMethod!, 0);
        var plain = await new AesEncryptionService().DecryptAsync(Convert.FromBase64String(base64), metadata, key, 600_000);
        return Encoding.UTF8.GetString(plain);
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task AnalyzeAsync_EncryptedClip_IsCountedAndExplained()
    {
        var folder = CreateEncryptedFixture();
        try
        {
            var preview = await CreateService().AnalyzeAsync(folder);

            await Assert.That(preview.EncryptedClipCount).IsEqualTo(2);
            await Assert.That(preview.Warnings.Any(p => p.Contains("encryption key", StringComparison.Ordinal))).IsTrue();
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_EncryptedClipsWithTheirKeys_ImportsEachEncryptedWithTheKeyThatOpensIt()
    {
        var folder = CreateEncryptedFixture();
        try
        {
            await CreateEmptyTargetAsync();

            var result = await CreateService().ImportAsync(new ClipMate7ImportOptions
            {
                SourceFolder = folder,
                TargetDatabasePath = _targetPath,
                EncryptionKeys = [_otherEncryptionKey, _encryptionKey],
            });

            await Assert.That(result.ClipsImported).IsEqualTo(5);
            await Assert.That(result.EncryptedClipsImported).IsEqualTo(2);
            await Assert.That(result.EncryptedClipsSkipped).IsEqualTo(0);

            await using var context = CreateTargetContext();
            var clip = await context.Clips.SingleAsync(p => p.Id == _passwordDemoClipId);
            await Assert.That(clip.Encrypted).IsTrue();
            await Assert.That(clip.EncryptionSalt).IsNotNull();
            await Assert.That(clip.EncryptionMethod).IsEqualTo(EncryptionMetadata.AesGcmAlgorithm);
            await Assert.That(clip.ContentHash).IsEmpty();

            // Stored encrypted (Base64 ciphertext), and decrypts with the ClipMate 7 key
            var text = await context.BlobTxt.SingleAsync(p => p.ClipId == _passwordDemoClipId);
            await Assert.That(text.Data).IsNotEqualTo("webAuthn.js");
            await Assert.That(await DecryptAsync(text.Data, clip, _encryptionKey)).IsEqualTo("webAuthn.js");
            await Assert.That(await DecryptAsync(clip.Title!, clip, _encryptionKey)).IsEqualTo("webAuthn.js");

            // The other clip keeps its own key
            var symbolDemo = await context.Clips.SingleAsync(p => p.Id == _symbolDemoClipId);
            var symbolText = await context.BlobTxt.SingleAsync(p => p.ClipId == _symbolDemoClipId);
            await Assert.That(symbolDemo.Encrypted).IsTrue();
            await Assert.That(await DecryptAsync(symbolText.Data, symbolDemo, _otherEncryptionKey)).IsEqualTo("second secret");
            await Assert.That(await DecryptAsync(symbolDemo.Title!, symbolDemo, _otherEncryptionKey)).IsEqualTo("Demo showing @ symbol");

            // Clips that were not encrypted in ClipMate 7 stay plain
            var welcome = await context.Clips.SingleAsync(p => p.Id == _welcomeClipId);
            await Assert.That(welcome.Encrypted).IsFalse();
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    [Arguments(null)]
    [Arguments("wrong")]
    public async Task ImportAsync_EncryptedClipsWithoutTheirKeys_AreSkipped(string? key)
    {
        var folder = CreateEncryptedFixture();
        try
        {
            await CreateEmptyTargetAsync();

            var result = await CreateService().ImportAsync(new ClipMate7ImportOptions
            {
                SourceFolder = folder,
                TargetDatabasePath = _targetPath,
                EncryptionKeys = key is null ? [] : [key],
            });

            await Assert.That(result.ClipsImported).IsEqualTo(3);
            await Assert.That(result.EncryptedClipsImported).IsEqualTo(0);
            await Assert.That(result.EncryptedClipsSkipped).IsEqualTo(2);

            await using var context = CreateTargetContext();
            await Assert.That(await context.Clips.AnyAsync(p => p.Id == _passwordDemoClipId || p.Id == _symbolDemoClipId)).IsFalse();
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_KeyForOnlySomeEncryptedClips_ImportsThoseAndSkipsTheRest()
    {
        var folder = CreateEncryptedFixture();
        try
        {
            await CreateEmptyTargetAsync();

            var result = await CreateService().ImportAsync(new ClipMate7ImportOptions
            {
                SourceFolder = folder,
                TargetDatabasePath = _targetPath,
                EncryptionKeys = [_encryptionKey],
            });

            await Assert.That(result.EncryptedClipsImported).IsEqualTo(1);
            await Assert.That(result.EncryptedClipsSkipped).IsEqualTo(1);

            await using var context = CreateTargetContext();
            await Assert.That(await context.Clips.AnyAsync(p => p.Id == _passwordDemoClipId)).IsTrue();
            await Assert.That(await context.Clips.AnyAsync(p => p.Id == _symbolDemoClipId)).IsFalse();
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task CountDecryptableClipsAsync_CountsClipsAnyKeyOpens()
    {
        var folder = CreateEncryptedFixture();
        try
        {
            var service = CreateService();

            await Assert.That(await service.CountDecryptableClipsAsync(folder, [])).IsEqualTo(0);
            await Assert.That(await service.CountDecryptableClipsAsync(folder, ["wrong"])).IsEqualTo(0);
            await Assert.That(await service.CountDecryptableClipsAsync(folder, [_encryptionKey])).IsEqualTo(1);
            await Assert.That(await service.CountDecryptableClipsAsync(folder, [_encryptionKey, "wrong", _otherEncryptionKey])).IsEqualTo(2);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_KeyClipMateCannotEncryptWith_SkipsEncryptedClipsWithWarning()
    {
        var folder = CreateEncryptedFixture();
        try
        {
            await CreateEmptyTargetAsync();

            // ClipMate 7 accepted any key; ClipMate's own encryption needs at least 4 characters
            var result = await CreateService().ImportAsync(new ClipMate7ImportOptions
            {
                SourceFolder = folder,
                TargetDatabasePath = _targetPath,
                EncryptionKeys = ["tst"],
            });

            await Assert.That(result.EncryptedClipsSkipped).IsEqualTo(2);
            await Assert.That(result.Warnings.First()).Contains("cannot encrypt");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // ==================== Code pages ====================

    private const int _symbolDemoId = 2;
    private const int _symbolDemoTextId = 2;

    // "Здравей" in Windows-1251
    private static readonly byte[] _bulgarianBytes = [0xC7, 0xE4, 0xF0, 0xE0, 0xE2, 0xE5, 0xE9];
    private const string _bulgarian = "\u0417\u0434\u0440\u0430\u0432\u0435\u0439";

    // The same bytes in Windows-1253, "Ηδπΰβει"
    private const string _bulgarianBytesAsGreek = "\u0397\u03B4\u03C0\u03B0\u03B2\u03B5\u03B9";

    private static string CopyFixture()
    {
        var folder = Directory.CreateTempSubdirectory("cm7codepage").FullName;
        foreach (var item in Directory.GetFiles(FixtureFolder))
            File.Copy(item, Path.Combine(folder, Path.GetFileName(item)));

        return folder;
    }

    private static void WriteString(byte[] record, DbisamField field, byte[] value)
    {
        var padded = new byte[field.Size];
        value.AsSpan(0, Math.Min(value.Length, padded.Length)).CopyTo(padded);
        WriteValue(record, field, padded);
    }

    private static void PatchTitle(string folder, int? locale, byte[] title, bool custom = false) =>
        PatchRecord(folder, "clip", "ID", _symbolDemoId, (record, field) =>
        {
            WriteString(record, field("TITLE"), title);
            WriteValue(record, field("CUSTOMTITLE"), [custom ? (byte)1 : (byte)0, 0]);
            WriteValue(record, field("LOCALE"), BitConverter.GetBytes(locale ?? 0));
            if (locale is null)
                record[field("LOCALE").Offset] = 0; // NULL
        });

    /// <summary>
    /// Imports a patched copy of the fixture on a PC with the given ANSI code page, then deletes the copy.
    /// </summary>
    private async Task ImportAsync(string folder, int computerCodePage, params string[] keys)
    {
        try
        {
            await CreateEmptyTargetAsync();
            await CreateService(computerCodePage: computerCodePage).ImportAsync(new ClipMate7ImportOptions
            {
                SourceFolder = folder,
                TargetDatabasePath = _targetPath,
                EncryptionKeys = keys,
            });
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    [Arguments(1026, 1252, new byte[] { 0xC7, 0xE4, 0xF0, 0xE0, 0xE2, 0xE5, 0xE9 }, _bulgarian)]
    [Arguments(1032, 1252, new byte[] { 0xC3, 0xE5, 0xE9, 0xE1 }, "\u0393\u03B5\u03B9\u03B1")] // Greek
    [Arguments(1041, 1252, new byte[] { 0x93, 0xFA, 0x96, 0x7B }, "\u65E5\u672C")] // Japanese, double-byte
    [Arguments(1033, 1251, new byte[] { 0x63, 0x61, 0x66, 0xE9, 0x80 }, "caf\u00E9\u20AC")] // English on a Bulgarian PC
    [Arguments(null, 1251, new byte[] { 0xC7, 0xE4, 0xF0, 0xE0, 0xE2, 0xE5, 0xE9 }, _bulgarian)] // No locale
    [Arguments(0, 1251, new byte[] { 0xC7, 0xE4, 0xF0, 0xE0, 0xE2, 0xE5, 0xE9 }, _bulgarian)]
    [Arguments(1081, 1251, new byte[] { 0xC7, 0xE4, 0xF0, 0xE0, 0xE2, 0xE5, 0xE9 }, _bulgarian)] // Hindi has no ANSI code page
    [Arguments(987654, 1251, new byte[] { 0xC7, 0xE4, 0xF0, 0xE0, 0xE2, 0xE5, 0xE9 }, _bulgarian)] // Unknown locale
    public async Task ImportAsync_PlainTextAndAutomaticTitle_AreDecodedWithTheClipLocale(int? locale, int computerCodePage, byte[] data, string expected)
    {
        // Arrange
        var folder = CopyFixture();
        PatchTitle(folder, locale, data);
        WriteText(folder, _symbolDemoTextId, data);

        // Act
        await ImportAsync(folder, computerCodePage);

        // Assert
        await using var context = CreateTargetContext();
        var clip = await context.Clips.SingleAsync(p => p.Id == _symbolDemoClipId);
        var text = await context.BlobTxt.SingleAsync(p => p.ClipId == _symbolDemoClipId);
        await Assert.That(text.Data).IsEqualTo(expected);
        await Assert.That(clip.Title).IsEqualTo(expected);
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_CustomTitle_IsDecodedWithTheComputerCodePage()
    {
        // Arrange
        var folder = CopyFixture();
        PatchTitle(folder, 1026, _bulgarianBytes, true);

        // Act
        await ImportAsync(folder, 1253);

        // Assert
        await using var context = CreateTargetContext();
        var clip = await context.Clips.SingleAsync(p => p.Id == _symbolDemoClipId);
        await Assert.That(clip.Title).IsEqualTo(_bulgarianBytesAsGreek);
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_CollectionTitleAndNickname_AreDecodedWithTheComputerCodePage()
    {
        // Arrange
        var folder = CopyFixture();
        int collectionId, shortcutId;
        using (var table = DbisamTable.Open(folder, "coll"))
            collectionId = table.ReadRecords().Single(p => p.GetGuid("COLL_GUID") == _samplesId).GetInt32("ID")!.Value;

        using (var table = DbisamTable.Open(folder, "shortcut"))
            shortcutId = table.ReadRecords().Single().GetInt32("ID")!.Value;

        PatchRecord(folder, "coll", "ID", collectionId, (record, field) => WriteString(record, field("TITLE"), _bulgarianBytes));
        PatchRecord(folder, "shortcut", "ID", shortcutId, (record, field) => WriteString(record, field("NICKNAME"), _bulgarianBytes));

        // Act
        await ImportAsync(folder, 1251);

        // Assert
        await using var context = CreateTargetContext();
        await Assert.That((await context.Collections.SingleAsync(p => p.Id == _samplesId)).Title).IsEqualTo(_bulgarian);
        await Assert.That((await context.Shortcuts.SingleAsync()).Nickname).IsEqualTo(_bulgarian);
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    [Arguments(1026, new byte[] { 0xC7, 0xE4, 0xF0, 0xE0, 0xE2, 0xE5, 0xE9 }, _bulgarian)]
    [Arguments(1041, new byte[] { 0x93, 0xFA, 0x96, 0x7B, 0x93 }, "\u65E5\u672C")] // Cut in the middle of a character
    public async Task ImportAsync_EncryptedTitle_IsDecodedWithTheClipLocale(int locale, byte[] title, string expected)
    {
        // Arrange: RC4 is a stream cipher, so the fixture's known title gives the keystream
        var keystream = Convert.FromBase64String("msj0vX2R+1WBbj3BXI5VDVTeuhzT")
            .Zip(Encoding.ASCII.GetBytes("Demo showing @ symbol"), (p, q) => (byte)(p ^ q));

        var cipher = title.Zip(keystream, (p, q) => (byte)(p ^ q)).ToArray();
        var folder = CreateEncryptedFixture();
        PatchTitle(folder, locale, Encoding.ASCII.GetBytes(Convert.ToBase64String(cipher)));

        // Act
        await ImportAsync(folder, 1252, _otherEncryptionKey);

        // Assert
        await using var context = CreateTargetContext();
        var clip = await context.Clips.SingleAsync(p => p.Id == _symbolDemoClipId);
        await Assert.That(await DecryptAsync(clip.Title!, clip, _otherEncryptionKey)).IsEqualTo(expected);
    }

    [Test]
    [Category("Integration")]
    [Category("ClipMate7Import")]
    public async Task ImportAsync_DoubleByteTitleCutAtTheFieldWidth_DropsTheHalfCharacter()
    {
        // Arrange: "a", then two-byte characters up to a field width that ends after the first byte of one
        var folder = CopyFixture();
        int width;
        using (var table = DbisamTable.Open(folder, "clip"))
            width = table.Fields.Single(p => p.Name == "TITLE").Size;

        var length = width % 2 == 0 ? width : width - 1;
        var title = new byte[length];
        title[0] = (byte)'a';
        for (var i = 1; i < length; i++)
            title[i] = i % 2 == 1 ? (byte)0x93 : (byte)0xFA;

        PatchTitle(folder, 1041, title);

        // Act
        await ImportAsync(folder, 1252);

        // Assert
        await using var context = CreateTargetContext();
        var clip = await context.Clips.SingleAsync(p => p.Id == _symbolDemoClipId);
        await Assert.That(clip.Title).IsEqualTo("a" + new string('\u65E5', (length - 2) / 2));
    }
}
