namespace ClipMate.App.Models;

/// <summary>
/// The clips dragged out of a clip list, for ClipMate's own windows. Other programs are offered the clips' Formats instead.
/// </summary>
/// <param name="DatabaseKey">The Database the clips are in.</param>
/// <param name="ClipIds">The clips, in the order shown.</param>
/// <param name="CanMove">Whether they can be moved. The clips of a Remote Database or a read-only one can only be copied.</param>
/// <param name="AsksForAction">Whether dropping them asks to copy or move them, as they were dragged with the right button.</param>
public sealed record ClipDragData(string DatabaseKey, IReadOnlyList<Guid> ClipIds, bool CanMove, bool AsksForAction);
