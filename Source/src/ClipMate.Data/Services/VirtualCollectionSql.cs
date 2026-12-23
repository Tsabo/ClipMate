using ClipMate.Core.Models.Configuration;

namespace ClipMate.Data.Services;

/// <summary>
/// The placeholders a Smart or SQL-based collection's stored SQL may use.
/// </summary>
internal static class VirtualCollectionSql
{
    /// <summary>
    /// Replaces SQL query placeholders with actual values.
    /// Supported placeholders:
    /// - #DATE# - Today's date at midnight (YYYY-MM-DD HH:MM:SS)
    /// - #DATEMINUSLIMIT# - Date minus retention limit days
    /// - #DATELASTIMPORT# - Date and time of the last import, or 30 days ago if there was none
    /// - #DATELASTEXPORT# - Date and time of the last export, or 30 days ago if there was none
    /// </summary>
    /// <param name="sqlQuery">The stored SQL.</param>
    /// <param name="retentionLimit">The collection's limit, in days.</param>
    /// <param name="export">Where the dates of the last import and export are kept.</param>
    public static string ReplacePlaceholders(string sqlQuery, int retentionLimit, ExportConfiguration export)
    {
        var now = DateTime.Now;
        var today = now.Date; // Midnight today
        var dateMinusLimit = today.AddDays(-retentionLimit);

        // Format dates for SQLite (ISO 8601 format: YYYY-MM-DD HH:MM:SS)
        var todayStr = today.ToString("yyyy-MM-dd HH:mm:ss");
        var dateMinusLimitStr = dateMinusLimit.ToString("yyyy-MM-dd HH:mm:ss");

        var lastImportStr = FormatOrDefault(export.DateLastImport);
        var lastExportStr = FormatOrDefault(export.DateLastExport);

        // Replace all placeholders
        var result = sqlQuery
            .Replace("#DATE#", todayStr, StringComparison.OrdinalIgnoreCase)
            .Replace("#DATEMINUSLIMIT#", dateMinusLimitStr, StringComparison.OrdinalIgnoreCase)
            .Replace("#DATELASTIMPORT#", lastImportStr, StringComparison.OrdinalIgnoreCase)
            .Replace("#DATELASTEXPORT#", lastExportStr, StringComparison.OrdinalIgnoreCase);

        return result;

        // Capture times are stored as local time
        string FormatOrDefault(DateTime? date) =>
            (date is { Kind: DateTimeKind.Utc } utc ? utc.ToLocalTime() : date ?? today.AddDays(-30)).ToString("yyyy-MM-dd HH:mm:ss");
    }
}
