using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClipMate.App.Models;
using ClipMate.App.Services;
using ClipMate.Core.Constants;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Tests.Unit.Fakes;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;

namespace ClipMate.Tests.Unit.Services;

public class ClipThumbnailReaderTests
{
    private readonly IDecryptedBlobCacheService _blobCache = A.Fake<IDecryptedBlobCacheService>();
    private readonly FakeDatabase _database;
    private readonly FakeDatabases _databases = new();
    private readonly Guid _formatId = Guid.NewGuid();
    private readonly RecordingLogger<ClipThumbnailReader> _logger = new();
    private readonly WeakReferenceMessenger _messenger = new();

    public ClipThumbnailReaderTests()
    {
        _database = _databases.AddLocal("local", "My Clips");
        A.CallTo(() => _blobCache.GetDecryptedBlobs(A<Guid>._)).Returns(null);
    }

    [Test]
    public async Task ReadAsync_Text_GivesItsStartAndLeavesTheListsClipAlone()
    {
        // Arrange
        var clip = AddTextClip("\r\n\r\n   first line\r\nsecond line" + new string('a', 5000));
        using var reader = CreateReader();

        // Act
        var thumbnail = await reader.ReadAsync(clip, "local", CancellationToken.None);

        // Assert
        await Assert.That(thumbnail!.Text).StartsWith("first line");
        await Assert.That(thumbnail.Text!.Length).IsLessThan(500);
        await Assert.That(thumbnail.Image).IsNull();
        await Assert.That(clip.TextContent).IsNull();
    }

    [Test]
    public async Task ReadAsync_Picture_GivesASmallOne()
    {
        // Arrange
        var clip = AddPictureClip(Png(1000, 500));
        using var reader = CreateReader();

        // Act
        var thumbnail = await reader.ReadAsync(clip, "local", CancellationToken.None);

        // Assert
        var image = (BitmapSource)thumbnail!.Image!;
        await Assert.That(image.PixelWidth).IsEqualTo(ClipThumbnailReader.ImageSize);
        await Assert.That(image.PixelHeight).IsEqualTo(ClipThumbnailReader.ImageSize / 2);
        await Assert.That(image.IsFrozen).IsTrue();
    }

    [Test]
    public async Task ReadAsync_DamagedPicture_GivesAnEmptyThumbnail()
    {
        // Arrange
        var clip = AddPictureClip([1, 2, 3, 4]);
        using var reader = CreateReader();

        // Act
        var thumbnail = await reader.ReadAsync(clip, "local", CancellationToken.None);

        // Assert
        await Assert.That(thumbnail).IsEqualTo(new ClipThumbnail(null, null));
    }

    [Test]
    public async Task ReadAsync_EncryptedClip_GivesItsTextOnlyWhileUnlocked()
    {
        // Arrange
        var clip = AddTextClip("ciphertext", true);
        using var reader = CreateReader();

        // Act
        var locked = await reader.ReadAsync(clip, "local", CancellationToken.None);
        A.CallTo(() => _blobCache.GetDecryptedBlobs(clip.Id)).Returns(new DecryptedBlobData([TextOf(clip.Id, "secret")], [], [], []));
        var unlocked = await reader.ReadAsync(clip, "local", CancellationToken.None);
        A.CallTo(() => _blobCache.GetDecryptedBlobs(clip.Id)).Returns(null);

        // Assert
        await Assert.That(locked).IsEqualTo(ClipThumbnail.Locked);
        await Assert.That(unlocked!.Text).IsEqualTo("secret");
        await Assert.That(reader.Find(clip, "local")).IsEqualTo(ClipThumbnail.Locked);
    }

    [Test]
    public async Task Find_ClipEncryptedAfterItWasRead_ShowsNothingOfIt()
    {
        // Arrange
        var clip = AddTextClip("plain");
        using var reader = CreateReader();
        await reader.ReadAsync(clip, "local", CancellationToken.None);

        // Act
        clip.Encrypted = true;
        var encrypted = reader.Find(clip, "local");
        clip.Encrypted = false;
        var decryptedAgain = reader.Find(clip, "local");

        // Assert
        await Assert.That(encrypted).IsEqualTo(ClipThumbnail.Locked);
        await Assert.That(decryptedAgain).IsNull();
    }

    [Test]
    public async Task Find_ReadClip_IsRememberedUntilItChanges()
    {
        // Arrange
        var clip = AddTextClip("text");
        using var reader = CreateReader();
        var before = reader.Find(clip, "local");
        var read = await reader.ReadAsync(clip, "local", CancellationToken.None);

        // Act
        var remembered = reader.Find(clip, "local");
        _messenger.Send(new ClipUpdatedMessage(clip.Id, "New title"));

        // Assert
        await Assert.That(before).IsNull();
        await Assert.That(remembered).IsSameReferenceAs(read);
        await Assert.That(reader.Find(clip, "other")).IsNull();
        await Assert.That(reader.Find(clip, "local")).IsNull();
    }

    [Test]
    public async Task ReadAsync_MoreClipsThanAreRemembered_ForgetsTheFirst()
    {
        // Arrange
        var clips = Enumerable.Range(0, ClipThumbnailReader.MaxRemembered + 1).Select(p => AddTextClip($"text {p}")).ToList();
        using var reader = CreateReader();

        // Act
        foreach (var item in clips)
            await reader.ReadAsync(item, "local", CancellationToken.None);

        // Assert
        await Assert.That(reader.Find(clips[0], "local")).IsNull();
        await Assert.That(reader.Find(clips[1], "local")).IsNotNull();
        await Assert.That(reader.Find(clips[^1], "local")).IsNotNull();
    }

    [Test]
    public async Task ReadAsync_DatabaseUnavailable_GivesNothing()
    {
        // Arrange
        var clip = AddTextClip("text");
        _database.IsAvailable = false;
        using var reader = CreateReader();

        // Act and assert
        await Assert.That(await reader.ReadAsync(clip, "local", CancellationToken.None)).IsNull();
    }

    [Test]
    public async Task ReadAsync_NoLongerShown_IsCanceled()
    {
        // Arrange
        var clip = AddTextClip("text");
        using var reader = CreateReader();

        // Act and assert
        await Assert.That(async () => await reader.ReadAsync(clip, "local", new CancellationToken(true))).Throws<OperationCanceledException>();
    }

    private ClipThumbnailReader CreateReader() => new(_databases, _blobCache, _messenger, _logger);

    private BlobTxt TextOf(Guid clipId, string text) => new() { Id = Guid.NewGuid(), ClipId = clipId, ClipDataId = _formatId, Data = text };

    private Clip AddTextClip(string text, bool isEncrypted = false)
    {
        var clip = new Clip { Id = Guid.NewGuid(), Title = "Title", Encrypted = isEncrypted, HasText = true };
        var format = new ClipData { Id = _formatId, ClipId = clip.Id, Format = Formats.UnicodeText.Code, FormatName = Formats.UnicodeText.Name, StorageType = StorageType.Text };
        _database.WithContent(new ClipContent(clip, [format], [TextOf(clip.Id, text)], [], [], []));
        return clip;
    }

    private Clip AddPictureClip(byte[] picture)
    {
        var clip = new Clip { Id = Guid.NewGuid(), Title = "Title", HasBitmap = true };
        var format = new ClipData { Id = _formatId, ClipId = clip.Id, Format = Formats.Bitmap.Code, FormatName = Formats.Bitmap.Name, StorageType = StorageType.Png };
        var blob = new BlobPng { Id = Guid.NewGuid(), ClipId = clip.Id, ClipDataId = _formatId, Data = picture };
        _database.WithContent(new ClipContent(clip, [format], [], [], [blob], []));
        return clip;
    }

    private static byte[] Png(int width, int height)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, new byte[width * height * 3], width * 3)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
