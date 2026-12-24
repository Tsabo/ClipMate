using ClipMate.Core.Models.Configuration;
using ClipMate.Data.Services;

namespace ClipMate.App.Helpers;

/// <summary>
/// Extensions for <see cref="IDatabaseManager" />.
/// </summary>
public static class DatabaseManagerExtensions
{
    /// <summary>
    /// Closes a database that is open, for work that replaces its file, and opens it again whether or not that worked.
    /// </summary>
    public static async Task WhileClosedAsync(this IDatabaseManager databaseManager,
        ClipMateConfiguration configuration,
        DatabaseConfiguration database,
        Func<Task> work)
    {
        var key = databaseManager.GetLoadedDatabases().Any(IsDatabase)
            ? configuration.Databases.FirstOrDefault(p => IsDatabase(p.Value)).Key
            : null;

        if (key == null)
        {
            await work();
            return;
        }

        databaseManager.UnloadDatabase(key);
        try
        {
            await work();
        }
        finally
        {
            await databaseManager.LoadDatabaseAsync(key);
        }

        bool IsDatabase(DatabaseConfiguration other) => string.Equals(other.FilePath, database.FilePath, StringComparison.OrdinalIgnoreCase);
    }
}
