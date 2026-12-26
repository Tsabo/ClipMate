namespace ClipMate.Core.Events;

/// <summary>
/// Sent on the UI thread when the collection tree was loaded, again after a collection or Database was added, renamed,
/// moved, deleted, opened or closed.
/// </summary>
public sealed record CollectionTreeLoadedEvent;
