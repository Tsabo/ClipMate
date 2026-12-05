using ClipMate.Core.Models;

namespace ClipMate.Platform.Services.Printing;

/// <summary>
/// Clips to print, split by the report each one prints in.
/// </summary>
/// <param name="Text">Text clips, for the text report.</param>
/// <param name="LargePictures">Pictures at or over the large picture threshold, for the large picture report.</param>
/// <param name="SmallPictures">Pictures under the threshold on both sides, for the small picture report.</param>
public sealed record SortedPrintClips(
    IReadOnlyList<PrintClipData> Text,
    IReadOnlyList<PrintClipData> LargePictures,
    IReadOnlyList<PrintClipData> SmallPictures);
