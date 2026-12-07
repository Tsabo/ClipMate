namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// How the Bitmap and Picture tabs show an image, as ClipMate 7's Bitmap tab offers (its <c>BmpScroll</c> setting).
/// </summary>
public enum ImageViewMode
{
    /// <summary>
    /// Fitted to the space, keeping its proportions; the mouse wheel zooms.
    /// </summary>
    Scale,

    /// <summary>
    /// At actual size, with scroll bars when it is bigger than the space.
    /// </summary>
    Scroll,

    /// <summary>
    /// Stretched to fill the space, ignoring its proportions.
    /// </summary>
    Stretch
}
