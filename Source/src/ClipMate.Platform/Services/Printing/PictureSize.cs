namespace ClipMate.Platform.Services.Printing;

/// <summary>
/// A picture's size in pixels.
/// </summary>
/// <param name="Width">Its width in pixels.</param>
/// <param name="Height">Its height in pixels.</param>
public readonly record struct PictureSize(int Width, int Height);
