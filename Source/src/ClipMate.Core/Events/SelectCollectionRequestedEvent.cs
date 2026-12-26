namespace ClipMate.Core.Events;

/// <summary>
/// Select Collection (F8) and the clip list's Select Another Collection: pick a collection to show.
/// </summary>
public sealed class SelectCollectionRequestedEvent
{
    /// <summary>
    /// Whether it is for the clip list in use, which may be the one tacked to a collection, rather than for the active collection.
    /// </summary>
    public bool ForListInUse { get; init; }
}
