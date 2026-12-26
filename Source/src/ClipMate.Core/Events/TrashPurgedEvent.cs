namespace ClipMate.Core.Events;

/// <summary>
/// Clips in a Trashcan were removed for good, all of them or the old ones. Can be sent from any thread.
/// </summary>
public record TrashPurgedEvent;
