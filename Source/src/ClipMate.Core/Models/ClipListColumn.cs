namespace ClipMate.Core.Models;

/// <summary>
/// The clip list's columns a collection can be sorted by, with the numbers ClipMate 7 stores for them: a column's
/// position in its list, counted from 1.
/// </summary>
/// <remarks>
/// ClipMate 7 also has 6 (ID), 7 (Shortcut), 8 (Encrypted), 9 (Macro) and 10 to 15 (the formats), which this list can't
/// be sorted by.
/// </remarks>
public enum ClipListColumn
{
    Title = 1,
    SortKey = 2,
    CapturedAt = 3,
    Size = 4,
    Source = 5,
    User = 16,
    SourceUrl = 17,
}
