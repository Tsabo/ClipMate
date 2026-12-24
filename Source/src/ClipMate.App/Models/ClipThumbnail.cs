using System.Windows.Media;

namespace ClipMate.App.Models;

/// <summary>
/// What the clip list's thumbnail view shows of a clip: its picture, or else the start of its text. A locked clip, or one
/// with neither, has none of these.
/// </summary>
public sealed record ClipThumbnail(ImageSource? Image, string? Text, bool IsLocked = false)
{
    /// <summary>
    /// An encrypted clip that isn't unlocked.
    /// </summary>
    public static ClipThumbnail Locked { get; } = new(null, null, true);
}
