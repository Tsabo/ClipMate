using System.IO;
using System.Windows.Media.Imaging;
using ClipMate.Core.Models;

namespace ClipMate.Platform.Services.Printing;

/// <summary>
/// Splits clips to print between the text, large picture and small picture reports, as ClipMate 7 does: a picture is
/// large when it is at least the threshold wide or high.
/// </summary>
public static class PrintClipSorter
{
    /// <summary>
    /// Splits <paramref name="clips" />, keeping their order within each report.
    /// </summary>
    /// <param name="clips">The clips to print.</param>
    /// <param name="largePictureThreshold">The size in pixels from which a picture is large.</param>
    /// <param name="measure">Reads a picture's size; null when it can't be read, which makes the picture large.</param>
    public static SortedPrintClips Sort(IReadOnlyList<PrintClipData> clips, int largePictureThreshold, Func<byte[], PictureSize?> measure)
    {
        ArgumentNullException.ThrowIfNull(clips);
        ArgumentNullException.ThrowIfNull(measure);

        var text = new List<PrintClipData>();
        var large = new List<PrintClipData>();
        var small = new List<PrintClipData>();

        foreach (var clip in clips)
        {
            if (!clip.IsImage)
                text.Add(clip);
            else if (clip.ImageData is { Length: > 0 } data && measure(data) is { } size && !IsLarge(size, largePictureThreshold))
                small.Add(clip);
            else
                large.Add(clip);
        }

        return new SortedPrintClips(text, large, small);
    }

    /// <summary>
    /// Gets whether a picture of <paramref name="size" /> prints in the large picture report.
    /// </summary>
    public static bool IsLarge(PictureSize size, int largePictureThreshold) =>
        size.Width >= largePictureThreshold || size.Height >= largePictureThreshold;

    /// <summary>
    /// Reads the size of a stored picture (PNG, JPEG, BMP and the other formats Windows decodes) without decoding its
    /// pixels; null when it isn't a picture Windows can read.
    /// </summary>
    public static PictureSize? Measure(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        try
        {
            using var stream = new MemoryStream(data, false);
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];

            return new PictureSize(frame.PixelWidth, frame.PixelHeight);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}
