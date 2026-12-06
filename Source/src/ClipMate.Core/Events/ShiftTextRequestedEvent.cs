namespace ClipMate.Core.Events;

/// <summary>
/// Request to shift the selected clips' text one column left or right, as ClipMate 7's Shift Left and Shift Right do.
/// </summary>
/// <param name="Right">Shifts right (adds a space to the start of each line) rather than left.</param>
/// <param name="AnyCharacter">For Shift Left, removes the first character of each line whatever it is, not only a space.</param>
public record ShiftTextRequestedEvent(bool Right, bool AnyCharacter = false);
