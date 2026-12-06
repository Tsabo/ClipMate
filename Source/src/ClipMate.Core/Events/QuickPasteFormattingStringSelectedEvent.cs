using ClipMate.Core.Models.Configuration;

namespace ClipMate.Core.Events;

/// <summary>
/// Sent when the QuickPaste formatting string used for the next paste changes, from the QuickPaste toolbar, the
/// <b>Select Formatting String</b> menu, or a change to the QuickPaste settings. The QuickPaste toolbar shows it.
/// </summary>
/// <param name="FormattingString">The formatting string now selected, or null for none.</param>
public record QuickPasteFormattingStringSelectedEvent(QuickPasteFormattingString? FormattingString);
