using ClipMate.Core.Constants;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ClipMate.Data;

/// <summary>
/// Refuses changes to read-only Databases before anything is written.
/// </summary>
internal static class DatabaseContextFactoryExtensions
{
    /// <summary>
    /// Throws if nothing may be written to a Database. Every service method that changes a Database calls this first, so a
    /// refused change does nothing at all and its message can be shown to the user.
    /// </summary>
    /// <param name="factory">Knows which Databases are read-only.</param>
    /// <param name="databaseKeyOrPath">The Database's configuration key or file path.</param>
    /// <exception cref="InvalidOperationException">The Database is read-only.</exception>
    public static void ThrowIfReadOnly(this IDatabaseContextFactory factory, string databaseKeyOrPath)
    {
        if (factory.IsReadOnly(databaseKeyOrPath))
            throw new InvalidOperationException(DatabaseMessages.ReadOnly);
    }

    /// <summary>
    /// Throws if this context was opened on a read-only Database.
    /// </summary>
    /// <exception cref="InvalidOperationException">The Database is read-only.</exception>
    public static void ThrowIfReadOnly(this ClipMateDbContext context)
    {
        if (context.IsReadOnly())
            throw new InvalidOperationException(DatabaseMessages.ReadOnly);
    }

    /// <summary>
    /// Whether this context was opened on a read-only Database, so SQLite refuses every write through it.
    /// </summary>
    public static bool IsReadOnly(this ClipMateDbContext context) =>
        context.Database.IsSqlite() &&
        context.Database.GetConnectionString() is { Length: > 0 } connectionString &&
        new SqliteConnectionStringBuilder(connectionString).Mode == SqliteOpenMode.ReadOnly;
}
