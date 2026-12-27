namespace ClipMate.App.Services;

/// <summary>
/// ClipMate Explorer, as <see cref="ExplorerWindowCoordinator" /> opens it.
/// </summary>
public interface IExplorerWindow
{
    /// <summary>
    /// Shows Explorer as it was before it went to the tray, maximized if it was, and activates it.
    /// </summary>
    void ShowAsBefore();

    /// <summary>
    /// Does the slow part of opening Explorer without showing it. Does nothing once Explorer has been shown.
    /// </summary>
    void Prepare();
}
