using ClipMate.Core.Models;

namespace ClipMate.Core.Events;

/// <summary>
/// A screen capture command or hotkey: take a picture of the screen and save it as a clip.
/// </summary>
/// <param name="Kind">What to capture.</param>
/// <param name="MonitorNumber">For <see cref="ScreenCaptureKind.Monitor" />, the monitor's number, from 1.</param>
public sealed record ScreenCaptureRequestedEvent(ScreenCaptureKind Kind, int MonitorNumber = 0);
