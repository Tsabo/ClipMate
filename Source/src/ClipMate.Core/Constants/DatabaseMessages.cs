namespace ClipMate.Core.Constants;

/// <summary>
/// Messages shown when an action can't be done to a Database.
/// </summary>
public static class DatabaseMessages
{
    /// <summary>
    /// Shown when an action would change a read-only Database (every Remote Database, and a local one with Read Only set in its properties).
    /// </summary>
    public const string ReadOnly = "This database is read-only, so nothing in it can be changed.";
}
