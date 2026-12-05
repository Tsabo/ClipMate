namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// One window's visibility and transparency, as ClipMate 7 saves them for each window (<c>visRotate</c> and
/// <c>Alpha</c>).
/// </summary>
public class WindowVisibilityConfiguration
{
    /// <summary>
    /// The lowest <see cref="Alpha" /> the Transparency dialog offers, as in ClipMate 7.
    /// </summary>
    public const int MinimumAlpha = 50;

    /// <summary>
    /// Fully opaque.
    /// </summary>
    public const int OpaqueAlpha = 255;

    /// <summary>
    /// ClipMate 7 treats an alpha at or above this as opaque and doesn't make the window transparent.
    /// </summary>
    public const int TransparentBelowAlpha = 240;

    /// <summary>
    /// Gets or sets what the window does when ClipMate loses focus.
    /// </summary>
    public WindowVisibility Mode { get; set; } = WindowVisibility.Normal;

    /// <summary>
    /// Gets or sets how opaque an Always On Top window is while ClipMate doesn't have focus, from
    /// <see cref="MinimumAlpha" /> to <see cref="OpaqueAlpha" />.
    /// </summary>
    public int Alpha { get; set; } = OpaqueAlpha;

    /// <summary>
    /// The alpha to show while ClipMate doesn't have focus, or null to stay opaque: only an Always On Top window turns
    /// transparent, and only below <see cref="TransparentBelowAlpha" />.
    /// </summary>
    public int? UnfocusedAlpha
    {
        get
        {
            if (Mode != WindowVisibility.AlwaysOnTop)
                return null;

            var alpha = Math.Clamp(Alpha, MinimumAlpha, OpaqueAlpha);

            return alpha < TransparentBelowAlpha ? alpha : null;
        }
    }
}
