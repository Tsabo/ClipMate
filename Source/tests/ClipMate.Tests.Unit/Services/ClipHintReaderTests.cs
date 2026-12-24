using ClipMate.App.Services;
using ClipMate.Core.Constants;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Tests.Unit.Fakes;
using FakeItEasy;

namespace ClipMate.Tests.Unit.Services;

public class ClipHintReaderTests
{
    private readonly IDecryptedBlobCacheService _blobCache = A.Fake<IDecryptedBlobCacheService>();
    private readonly ClipMateConfiguration _configuration = new();
    private readonly FakeDatabase _database;
    private readonly FakeDatabases _databases = new();
    private readonly RecordingLogger<ClipHintReader> _logger = new();

    public ClipHintReaderTests()
    {
        _database = _databases.AddLocal("local", "My Clips");
        A.CallTo(() => _blobCache.GetDecryptedBlobs(A<Guid>._)).Returns(null);
    }

    [Test]
    public async Task ReadAsync_ShortText_GivesAllOfItAndLeavesTheListsClipAlone()
    {
        // Arrange
        var clip = AddClip("one\r\ntwo\r\n");

        // Act
        var hint = await CreateReader().ReadAsync(clip, "local");

        // Assert
        await Assert.That(hint).IsEqualTo("one\ntwo");
        await Assert.That(clip.TextContent).IsNull();
    }

    [Test]
    public async Task ReadAsync_LongText_GivesTheFirst1024Characters()
    {
        // Arrange: the last character that fits is half an emoji
        var clip = AddClip(new string('a', ClipHintReader.MaxLength - 1) + "😀 and more");

        // Act
        var hint = await CreateReader().ReadAsync(clip, "local");

        // Assert
        await Assert.That(hint).IsEqualTo(new string('a', ClipHintReader.MaxLength - 1) + "…");
    }

    [Test]
    public async Task ReadAsync_ManyLines_GivesTheFirst20()
    {
        // Arrange
        var clip = AddClip(string.Join("\r\n", Enumerable.Range(1, 30)));

        // Act
        var hint = await CreateReader().ReadAsync(clip, "local");

        // Assert
        await Assert.That(hint).IsEqualTo(string.Join('\n', Enumerable.Range(1, ClipHintReader.MaxLines)) + "…");
    }

    [Test]
    public async Task ReadAsync_EncryptedClip_GivesItsTextOnlyWhileUnlocked()
    {
        // Arrange
        var clip = AddClip("ciphertext", true);

        // Act
        var locked = await CreateReader().ReadAsync(clip, "local");
        A.CallTo(() => _blobCache.GetDecryptedBlobs(clip.Id)).Returns(new DecryptedBlobData([TextOf(clip.Id, "secret")], [], [], []));
        var unlocked = await CreateReader().ReadAsync(clip, "local");

        // Assert
        await Assert.That(locked).IsNull();
        await Assert.That(unlocked).IsEqualTo("secret");
    }

    [Test]
    public async Task ReadAsync_TurnedOffOrNoTextOrUnavailable_GivesNothing()
    {
        // Arrange
        var clip = AddClip("text");
        var image = AddClip("text");
        image.HasText = false;
        var blank = AddClip(" \r\n");

        // Act and assert
        await Assert.That(await CreateReader().ReadAsync(image, "local")).IsNull();
        await Assert.That(await CreateReader().ReadAsync(blank, "local")).IsNull();
        await Assert.That(await CreateReader().ReadAsync(clip, null)).IsNull();
        _configuration.Appearance.ShowClipHint = false;
        await Assert.That(await CreateReader().ReadAsync(clip, "local")).IsNull();
        _configuration.Appearance.ShowClipHint = true;
        _database.IsAvailable = false;
        await Assert.That(await CreateReader().ReadAsync(clip, "local")).IsNull();
    }

    private readonly Guid _formatId = Guid.NewGuid();

    private BlobTxt TextOf(Guid clipId, string text) => new() { Id = Guid.NewGuid(), ClipId = clipId, ClipDataId = _formatId, Data = text };

    private Clip AddClip(string text, bool isEncrypted = false)
    {
        var clip = new Clip { Id = Guid.NewGuid(), Title = "Title", Encrypted = isEncrypted, HasText = true };
        var format = new ClipData { Id = _formatId, ClipId = clip.Id, Format = Formats.UnicodeText.Code, FormatName = Formats.UnicodeText.Name, StorageType = StorageType.Text };
        _database.WithContent(new ClipContent(clip, [format], [TextOf(clip.Id, text)], [], [], []));
        return clip;
    }

    private ClipHintReader CreateReader()
    {
        var configurationService = A.Fake<IConfigurationService>();
        A.CallTo(() => configurationService.Configuration).Returns(_configuration);
        return new ClipHintReader(_databases, _blobCache, configurationService, _logger);
    }
}
