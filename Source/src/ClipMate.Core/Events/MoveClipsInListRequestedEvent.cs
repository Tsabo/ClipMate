namespace ClipMate.Core.Events;

/// <summary>
/// Request to put clips of the clip list next to another of its clips, as when the user drags them there.
/// </summary>
/// <param name="ClipIds">The clips to move.</param>
/// <param name="TargetClipId">The clip they go next to.</param>
/// <param name="Below">Whether they go below that clip; otherwise above it.</param>
public sealed record MoveClipsInListRequestedEvent(IReadOnlyList<Guid> ClipIds, Guid TargetClipId, bool Below);
