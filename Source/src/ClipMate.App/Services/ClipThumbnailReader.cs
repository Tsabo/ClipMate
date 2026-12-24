using System.IO;
using ClipMate.App.Helpers;
using ClipMate.App.Models;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.Services;

/// <summary>
/// Reads clips for the clip list's thumbnail view, a few at a time and off the UI thread, and remembers the latest ones.
/// Encrypted clips are never remembered.
/// </summary>
public sealed class ClipThumbnailReader : IDisposable
{
    /// <summary>
    /// The longer side of a picture in pixels: twice its size in the list, for high-resolution screens.
    /// </summary>
    public const int ImageSize = 256;

    internal const int MaxRemembered = 500;
    private const int _maxTextLength = 400;

    private readonly IDecryptedBlobCacheService _blobCacheService;
    private readonly IDatabases _databases;
    private readonly ILogger<ClipThumbnailReader> _logger;
    private readonly SemaphoreSlim _loading = new(3);
    private readonly Queue<(string DatabaseKey, Guid ClipId)> _order = new();
    private readonly Dictionary<(string DatabaseKey, Guid ClipId), ClipThumbnail> _remembered = [];

    // Goes up with every changed clip, so what was read before a change isn't remembered after it
    private int _changes;

    public ClipThumbnailReader(IDatabases databases,
        IDecryptedBlobCacheService blobCacheService,
        IMessenger messenger,
        ILogger<ClipThumbnailReader> logger)
    {
        _databases = databases ?? throw new ArgumentNullException(nameof(databases));
        _blobCacheService = blobCacheService ?? throw new ArgumentNullException(nameof(blobCacheService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        ArgumentNullException.ThrowIfNull(messenger);
        messenger.Register<ClipUpdatedMessage>(this, (_, message) => Forget(message.ClipId));
    }

    /// <summary>
    /// The clip's thumbnail when it is known without reading the clip.
    /// </summary>
    public ClipThumbnail? Find(Clip clip, string databaseKey)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (clip.Encrypted)
        {
            // It may have been read before it was encrypted
            lock (_remembered)
                _remembered.Remove((databaseKey, clip.Id));

            return _blobCacheService.GetDecryptedBlobs(clip.Id) == null
                ? ClipThumbnail.Locked
                : null;
        }

        lock (_remembered)
            return _remembered.GetValueOrDefault((databaseKey, clip.Id));
    }

    /// <summary>
    /// Reads the clip and makes its thumbnail.
    /// </summary>
    /// <returns>The thumbnail, or null when the clip can't be read.</returns>
    /// <exception cref="OperationCanceledException">The clip is no longer shown.</exception>
    public async Task<ClipThumbnail?> ReadAsync(Clip clip, string databaseKey, CancellationToken cancellationToken)
    {
        await _loading.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Find(clip, databaseKey) is { } known)
                return known;

            var changes = Volatile.Read(ref _changes);
            return await Task.Run(async () =>
            {
                // Into a clip of its own, so the one in the list doesn't keep the content
                var content = await _databases.Get(databaseKey).GetClipContentAsync(clip.Id, cancellationToken);
                if (content == null)
                    return null;

                var readable = new Clip { Id = clip.Id };
                if (!content.PopulateReadableContent(readable, _blobCacheService.GetDecryptedBlobs(clip.Id)))
                    return ClipThumbnail.Locked;

                cancellationToken.ThrowIfCancellationRequested();
                var thumbnail = Make(readable);
                if (content.Clip.Encrypted)
                {
                    // It may have been locked while it was read
                    return _blobCacheService.GetDecryptedBlobs(clip.Id) == null
                        ? ClipThumbnail.Locked
                        : thumbnail;
                }

                Remember((databaseKey, clip.Id), thumbnail, changes);
                return thumbnail;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Could not read clip {ClipId} for its thumbnail", clip.Id);
            return null;
        }
        finally
        {
            _loading.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _loading.Dispose();

    private ClipThumbnail Make(Clip clip)
    {
        if (clip.ImageData is { Length: > 0 } imageData)
        {
            try
            {
                return new ClipThumbnail(ThumbnailImage.Decode(imageData, ImageSize), null);
            }
            catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException)
            {
                _logger.LogWarning(ex, "Could not make a thumbnail of the picture in clip {ClipId}", clip.Id);
            }
        }

        return new ClipThumbnail(null, StartOf(clip.TextContent));
    }

    private static string? StartOf(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        // Without the blank lines and indentation it may start with, which would leave the thumbnail empty
        var start = text.AsSpan().TrimStart();
        var length = Math.Min(start.Length, _maxTextLength);
        if (length < start.Length && char.IsHighSurrogate(start[length - 1]))
            length--;

        return start[..length].ToString();
    }

    private void Remember((string DatabaseKey, Guid ClipId) key, ClipThumbnail thumbnail, int changes)
    {
        lock (_remembered)
        {
            if (changes != _changes || !_remembered.TryAdd(key, thumbnail))
                return;

            _order.Enqueue(key);
            while (_order.Count > MaxRemembered)
                _remembered.Remove(_order.Dequeue());
        }
    }

    private void Forget(Guid clipId)
    {
        lock (_remembered)
        {
            _changes++;
            foreach (var item in _remembered.Keys.Where(p => p.ClipId == clipId).ToList())
                _remembered.Remove(item);
        }
    }
}
