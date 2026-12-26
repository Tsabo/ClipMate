namespace ClipMate.Core.Events;

/// <summary>
/// Event published when clips have been successfully deleted.
/// Allows UI to remove clips from the collection without a full reload.
/// </summary>
/// <param name="DeletedClipIds">The clips.</param>
/// <param name="DatabaseKey">The Database they were in, or null for any.</param>
public record ClipsDeletedEvent(IReadOnlyList<Guid> DeletedClipIds, string? DatabaseKey = null);
