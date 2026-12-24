using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.Services;

/// <summary>
/// Reads the start of a clip's text for the tooltip shown while the mouse is over the clip (ClipMate 7's Clip Hint).
/// </summary>
public sealed class ClipHintReader
{
    /// <summary>
    /// The most characters shown, as in ClipMate 7.
    /// </summary>
    public const int MaxLength = 1024;

    /// <summary>
    /// The most lines shown, so the tooltip fits on the screen.
    /// </summary>
    public const int MaxLines = 20;

    private readonly IDecryptedBlobCacheService _blobCacheService;
    private readonly IConfigurationService _configurationService;
    private readonly IDatabases _databases;
    private readonly ILogger<ClipHintReader> _logger;

    public ClipHintReader(IDatabases databases,
        IDecryptedBlobCacheService blobCacheService,
        IConfigurationService configurationService,
        ILogger<ClipHintReader> logger)
    {
        _databases = databases ?? throw new ArgumentNullException(nameof(databases));
        _blobCacheService = blobCacheService ?? throw new ArgumentNullException(nameof(blobCacheService));
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// The start of the clip's text, or null when it has none, it is encrypted and locked, or the hint is turned off.
    /// </summary>
    public async Task<string?> ReadAsync(Clip clip, string? databaseKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (!_configurationService.Configuration.Appearance.ShowClipHint || !clip.HasText || string.IsNullOrEmpty(databaseKey))
            return null;

        try
        {
            // Into a clip of its own, so the one in the list doesn't keep the content
            var content = await _databases.Get(databaseKey).GetClipContentAsync(clip.Id, cancellationToken);
            var readable = new Clip { Id = clip.Id };
            return content?.PopulateReadableContent(readable, _blobCacheService.GetDecryptedBlobs(clip.Id)) == true
                ? StartOf(readable.TextContent)
                : null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            // The tooltip still shows the title
            _logger.LogWarning(ex, "Could not read clip {ClipId} for its tooltip", clip.Id);
            return null;
        }
    }

    private static string? StartOf(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var length = Math.Min(text.Length, MaxLength);
        if (length < text.Length && char.IsHighSurrogate(text[length - 1]))
            length--;

        var lines = text[..length].ReplaceLineEndings("\n").Split('\n');
        var start = string.Join('\n', lines.Take(MaxLines)).TrimEnd();
        return length < text.TrimEnd().Length || lines.Skip(MaxLines).Any(p => !string.IsNullOrWhiteSpace(p))
            ? start + "…"
            : start;
    }
}
