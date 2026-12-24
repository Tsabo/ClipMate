using Windows.Win32;

namespace ClipMate.Platform.Helpers;

/// <summary>
/// The Shift key as it is right now, whichever program has the keyboard.
/// </summary>
public static class ShiftKey
{
    private const int _shift = 0x10;

    /// <summary>
    /// Gets whether either Shift key is held down.
    /// </summary>
    public static bool IsDown => PInvoke.GetAsyncKeyState(_shift) < 0;
}
