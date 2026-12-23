namespace ClipMate.Core.Constants;

/// <summary>
/// Messages shown when a change to a collection's clips is refused.
/// </summary>
public static class CollectionMessages
{
    /// <summary>
    /// Shown when an edit of a clip is refused because Read Only is set in the properties of its collection.
    /// </summary>
    public const string ReadOnly = "This collection is read-only, so its clips can't be edited. Move or copy a clip to another collection to change it.";

    /// <summary>
    /// Shown when a collection can't be deleted because the read-only collection <paramref name="title" /> is inside it.
    /// </summary>
    public static string ReadOnlyInside(string title) =>
        $"The read-only collection '{title}' is inside it. Turn off its Read Only setting or move it out first.";
}
