using ClipMate.Core.Models.Configuration;

namespace ClipMate.App.Views.Dialogs;

/// <summary>
/// ClipMate 7's Set Transparency dialog: how opaque an Always On Top window is while ClipMate doesn't have focus.
/// </summary>
public partial class TransparencyDialog
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TransparencyDialog" /> class.
    /// </summary>
    /// <param name="windowName">The window being set, such as "ClipMate Classic".</param>
    /// <param name="alpha">Its current alpha.</param>
    public TransparencyDialog(string windowName, int alpha)
    {
        InitializeComponent();

        WindowNameText.Text = $"Setting Transparency For: {windowName}";
        AlphaTrackBar.Minimum = WindowVisibilityConfiguration.MinimumAlpha;
        AlphaTrackBar.Maximum = WindowVisibilityConfiguration.OpaqueAlpha;
        AlphaTrackBar.Value = Math.Clamp(alpha, WindowVisibilityConfiguration.MinimumAlpha, WindowVisibilityConfiguration.OpaqueAlpha);
        Loaded += (_, _) => AlphaTrackBar.Focus();
    }

    /// <summary>
    /// The alpha chosen.
    /// </summary>
    public int Alpha => (int)Math.Round(AlphaTrackBar.Value);
}
