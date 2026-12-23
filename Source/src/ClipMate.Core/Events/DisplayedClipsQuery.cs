using ClipMate.Core.Models;

namespace ClipMate.Core.Events;

/// <summary>
/// Asks for the clips in the order the clip list shows them, which a column's sorting can make differ from the order they were
/// loaded in. The visible clip list answers, the active window's before any other.
/// </summary>
public sealed class DisplayedClipsQuery
{
    /// <summary>The clips from top to bottom, or null if no clip list is visible.</summary>
    public IReadOnlyList<Clip>? Clips { get; private set; }

    /// <summary>
    /// Answers the query.
    /// </summary>
    /// <param name="clips">The clips from top to bottom.</param>
    /// <param name="isActiveWindow">Whether the list is in the active window.</param>
    public void Answer(IReadOnlyList<Clip> clips, bool isActiveWindow)
    {
        if (Clips == null || isActiveWindow)
            Clips = clips;
    }
}
