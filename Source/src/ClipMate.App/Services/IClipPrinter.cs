namespace ClipMate.App.Services;

/// <summary>
/// Prints clips straight to the printer, without the preview dialog, with the Print options.
/// </summary>
public interface IClipPrinter
{
    /// <summary>
    /// Prints the clips on the printer chosen in the Print options. Throws when the report can't be made or printed.
    /// </summary>
    Task PrintAsync(IReadOnlyList<Guid> clipIds, string databaseKey);
}
