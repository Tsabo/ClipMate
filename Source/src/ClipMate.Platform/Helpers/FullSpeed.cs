using Windows.Win32;
using Windows.Win32.System.Threading;

namespace ClipMate.Platform.Helpers;

/// <summary>
/// Runs work the user is waiting for at full speed. Windows saves power by slowing down a program that shows no window,
/// which makes starting in the tray and opening a window from there take up to several times as long.
/// </summary>
public sealed class FullSpeed : IDisposable
{
    private static readonly Lock _lock = new();
    private static int _count;
    private bool _isDisposed;

    private FullSpeed()
    {
    }

    /// <summary>
    /// Turns that slowdown off until the result is disposed. Several can overlap: the last one lets Windows decide again.
    /// </summary>
    public static IDisposable Begin()
    {
        lock (_lock)
        {
            if (++_count == 1)
                SetThrottling(PInvoke.PROCESS_POWER_THROTTLING_EXECUTION_SPEED);
        }

        return new FullSpeed();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed)
                return;

            _isDisposed = true;
            if (--_count == 0)
                SetThrottling(0);
        }
    }

    // Controlled and not set is off; not controlled leaves it to Windows. Only speed is at stake, so a refusal is ignored.
    private static unsafe void SetThrottling(uint controlled)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
            return;

        var state = new PROCESS_POWER_THROTTLING_STATE
        {
            Version = PInvoke.PROCESS_POWER_THROTTLING_CURRENT_VERSION,
            ControlMask = controlled,
            StateMask = 0,
        };

        _ = PInvoke.SetProcessInformation(PInvoke.GetCurrentProcess(), PROCESS_INFORMATION_CLASS.ProcessPowerThrottling,
            &state, (uint)sizeof(PROCESS_POWER_THROTTLING_STATE));
    }
}
