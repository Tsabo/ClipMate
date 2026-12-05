using Windows.Win32;
using Windows.Win32.UI.HiDpi;

namespace ClipMate.Platform.ScreenCapture;

/// <summary>
/// Makes the current thread per-monitor DPI aware until disposed, so screen coordinates and pictures are in physical
/// pixels on every monitor rather than scaled to the main monitor's DPI.
/// </summary>
internal readonly struct PerMonitorDpiScope : IDisposable
{
    // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
    private static readonly DPI_AWARENESS_CONTEXT _perMonitorAwareV2 = new(-4);

    private readonly DPI_AWARENESS_CONTEXT _previous;

    private PerMonitorDpiScope(DPI_AWARENESS_CONTEXT previous)
    {
        _previous = previous;
    }

    public static PerMonitorDpiScope Enter() =>
        // Per-monitor awareness per thread arrived in Windows 10 1607; older Windows keeps the process's own
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393)
            ? new PerMonitorDpiScope(PInvoke.SetThreadDpiAwarenessContext(_perMonitorAwareV2))
            : default;

    public void Dispose()
    {
        // A null context means the switch failed (or never happened) and the thread kept its own
        if (_previous != default && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393))
            PInvoke.SetThreadDpiAwarenessContext(_previous);
    }
}
