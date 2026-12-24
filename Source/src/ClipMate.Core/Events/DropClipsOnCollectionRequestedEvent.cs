namespace ClipMate.Core.Events;

/// <summary>
/// Request to move or copy clips of a local Database to a collection they were dropped on.
/// </summary>
/// <param name="SourceDatabaseKey">The Database the clips are in.</param>
/// <param name="ClipIds">The clips.</param>
/// <param name="TargetDatabaseKey">The Database of the collection.</param>
/// <param name="TargetCollectionId">The collection.</param>
/// <param name="IsCopy">Whether to copy the clips; otherwise they are moved.</param>
public sealed record DropClipsOnCollectionRequestedEvent(
    string SourceDatabaseKey,
    IReadOnlyList<Guid> ClipIds,
    string TargetDatabaseKey,
    Guid TargetCollectionId,
    bool IsCopy);
