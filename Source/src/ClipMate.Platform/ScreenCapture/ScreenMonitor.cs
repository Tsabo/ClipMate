using System.Windows;

namespace ClipMate.Platform.ScreenCapture;

/// <summary>
/// One monitor, in the order Windows lists them (ClipMate 7's Monitor 1 is the first).
/// </summary>
/// <param name="PhysicalBounds">The monitor in physical pixels of the virtual desktop, as a screenshot of it measures.</param>
/// <param name="WindowBounds">
/// The monitor in the coordinates ClipMate's own windows use, which differ from the physical ones when Windows scales
/// ClipMate on a monitor whose scaling differs from the main one.
/// </param>
/// <param name="IsPrimary">Whether it is the main display.</param>
public sealed record ScreenMonitor(Int32Rect PhysicalBounds, Int32Rect WindowBounds, bool IsPrimary);
