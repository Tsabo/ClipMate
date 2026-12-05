using ClipMate.Core.Models;

namespace ClipMate.Core.Events;

/// <summary>
/// A screen capture is on the clipboard and is to be saved as <paramref name="Clip" />, an image clip with no Source
/// Application, as ClipMate 7 saves it: only its BITMAP Format, whatever the Application Profiles say.
/// </summary>
public sealed record ScreenCaptureTakenEvent(Clip Clip);
