namespace ClipMate.Data.Legacy.ClipMate7;

/// <summary>
/// The Collection Type of a ClipMate 7 collection, as its LISTTYPE column stores it.
/// </summary>
internal enum ClipMate7CollectionType
{
    Normal = 0,

    /// <summary>
    /// Holds other collections.
    /// </summary>
    Folder = 1,

    Trashcan = 2,

    /// <summary>
    /// The result of an SQL query.
    /// </summary>
    Virtual = 3,
}
