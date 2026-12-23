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
}
