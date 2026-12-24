using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClipMate.App.Helpers;

/// <summary>
/// Makes small pictures of large ones.
/// </summary>
public static class ThumbnailImage
{
    /// <summary>
    /// Decodes a picture straight to at most <paramref name="size" /> pixels on its longer side, keeping the aspect ratio.
    /// The result can be used on any thread.
    /// </summary>
    /// <exception cref="NotSupportedException">The data isn't a picture Windows can read.</exception>
    public static ImageSource Decode(byte[] imageData, int size)
    {
        using var header = new MemoryStream(imageData);
        var frame = BitmapFrame.Create(header, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        using var content = new MemoryStream(imageData);
        var thumbnail = new BitmapImage();
        thumbnail.BeginInit();
        thumbnail.StreamSource = content;
        thumbnail.CacheOption = BitmapCacheOption.OnLoad;
        if (frame.PixelWidth >= frame.PixelHeight)
            thumbnail.DecodePixelWidth = Math.Min(frame.PixelWidth, size);
        else
            thumbnail.DecodePixelHeight = Math.Min(frame.PixelHeight, size);

        thumbnail.EndInit();
        thumbnail.Freeze();
        return thumbnail;
    }
}
