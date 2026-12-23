using ClipMate.Core.Models;
using ClipMate.Core.Models.Search;

namespace ClipMate.Core.Repositories;

/// <summary>
/// Repository interface for managing Clip entities in the data store.
/// </summary>
public interface IClipRepository
{
    /// <summary>
    /// Retrieves a clip by its unique identifier.
    /// </summary>
    /// <param name="id">The clip's unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The clip if found; otherwise, null.</returns>
    Task<Clip?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The newest clip in a collection, outside the Trash, and its plain text: what a capture going into that collection
    /// is compared with to find a Duplicate.
    /// </summary>
    /// <param name="collectionId">The collection.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The clip's ID and its text (null when it has no plain text); null when the collection has no clips.</returns>
    Task<(Guid ClipId, string? Text)?> GetNewestPlainTextAsync(Guid collectionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves clips for a specific collection.
    /// </summary>
    /// <param name="collectionId">The collection's unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of clips in the collection.</returns>
    Task<IReadOnlyList<Clip>> GetByCollectionAsync(Guid collectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves one page of the clips of a collection, in the same order as <see cref="GetByCollectionAsync" />,
    /// with format flags but no content.
    /// </summary>
    /// <param name="collectionId">The collection's unique identifier.</param>
    /// <param name="offset">How many clips to skip.</param>
    /// <param name="count">The most clips to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ClipPage> GetPageByCollectionAsync(Guid collectionId, int offset, int count, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves one page of the clips of a folder, newest first (SortKey descending, then ID), with format flags but no
    /// content.
    /// </summary>
    /// <param name="folderId">The folder's unique identifier.</param>
    /// <param name="offset">How many clips to skip.</param>
    /// <param name="count">The most clips to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ClipPage> GetPageByFolderAsync(Guid folderId, int offset, int count, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves one page of the clips of a collection and of its folders at any depth, each clip once, newest first
    /// (SortKey descending, then ID), with format flags but no content.
    /// </summary>
    /// <param name="collectionId">The collection's unique identifier.</param>
    /// <param name="offset">How many clips to skip.</param>
    /// <param name="count">The most clips to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ClipPage> GetPageWithFoldersAsync(Guid collectionId, int offset, int count, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves one page of the deleted clips (the Trash), most recently deleted first; deleted clips with no deletion
    /// date follow, newest first (SortKey descending), then by ID. With format flags but no content.
    /// </summary>
    /// <param name="offset">How many clips to skip.</param>
    /// <param name="count">The most clips to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ClipPage> GetDeletedPageAsync(int offset, int count, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves favorite clips.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of favorite clips.</returns>
    Task<IReadOnlyList<Clip>> GetFavoritesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Searches clips by text content.
    /// </summary>
    /// <param name="searchText">The text to search for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of matching clips.</returns>
    Task<IReadOnlyList<Clip>> SearchAsync(string searchText, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a raw SQL query and returns matching clips.
    /// </summary>
    /// <param name="sqlQuery">The SQL query to execute.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of clips matching the SQL query.</returns>
    Task<IReadOnlyList<Clip>> ExecuteSqlQueryAsync(string sqlQuery, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a parameterized SQL query and returns matching clips.
    /// </summary>
    /// <param name="sqlQuery">The SQL query to execute, referencing parameters as <c>@Name</c>.</param>
    /// <param name="parameters">Parameter values keyed by name (without the <c>@</c> prefix).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of clips matching the SQL query.</returns>
    Task<IReadOnlyList<Clip>> ExecuteSqlQueryAsync(string sqlQuery, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a parameterized search query (a single SELECT of <c>Clips.*</c>) and returns its newest matches first,
    /// at most <paramref name="maxResults" /> of them, with the total number of matches. Cancelling
    /// <paramref name="cancellationToken" /> interrupts the query inside SQLite.
    /// </summary>
    /// <param name="sqlQuery">The SQL query, referencing parameters as <c>@Name</c>.</param>
    /// <param name="parameters">Parameter values keyed by name (without the <c>@</c> prefix).</param>
    /// <param name="maxResults">The most clips to return, or <c>null</c> for all of them.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<SearchMatches> ExecuteSearchQueryAsync(string sqlQuery, IReadOnlyDictionary<string, object?> parameters, int? maxResults,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a SQL query (a single SELECT of <c>Clips.*</c>, such as a SQL-based collection's) for one page of its
    /// clips, newest first (SortKey descending, then ID), with the total number of clips it returns. Only that page is
    /// read: the query is paged in SQL, not in memory.
    /// </summary>
    /// <param name="sqlQuery">The SQL query, with no placeholders left.</param>
    /// <param name="offset">How many clips to skip.</param>
    /// <param name="count">The most clips to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ClipPage> ExecuteSqlPageAsync(string sqlQuery, int offset, int count, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new clip in the data store.
    /// </summary>
    /// <param name="clip">The clip to create.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created clip with generated ID.</returns>
    Task<Clip> CreateAsync(Clip clip, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing clip in the data store.
    /// </summary>
    /// <param name="clip">The clip to update.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if updated successfully; otherwise, false.</returns>
    Task<bool> UpdateAsync(Clip clip, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a clip from the data store.
    /// </summary>
    /// <param name="id">The clip's unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if deleted successfully; otherwise, false.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes all clips older than the specified date.
    /// </summary>
    /// <param name="olderThan">Delete clips captured before this date.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of clips deleted.</returns>
    Task<int> DeleteOlderThanAsync(DateTime olderThan, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the clipboard format data for a clip.
    /// </summary>
    /// <param name="clipId">The clip's unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of clipboard formats stored for the clip.</returns>
    Task<IReadOnlyList<ClipData>> GetClipFormatsAsync(Guid clipId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all clips in a collection.
    /// Used by retention enforcement.
    /// </summary>
    /// <param name="collectionId">Collection identifier.</param>
    /// <returns>List of clips in the collection.</returns>
    Task<IReadOnlyList<Clip>> GetClipsInCollectionAsync(Guid collectionId);

    /// <summary>
    /// Moves multiple clips to a target collection.
    /// Updates CollectionId for each clip.
    /// </summary>
    /// <param name="clipIds">Clips to move.</param>
    /// <param name="targetCollectionId">Target collection.</param>
    Task MoveClipsToCollectionAsync(IEnumerable<Guid> clipIds, Guid targetCollectionId);

    /// <summary>
    /// Deletes multiple clips permanently.
    /// </summary>
    /// <param name="clipIds">Clips to delete.</param>
    Task DeleteClipsAsync(IEnumerable<Guid> clipIds);

    /// <summary>
    /// Soft-deletes clips by setting Del=true (moves to Trashcan).
    /// </summary>
    /// <param name="clipIds">Clips to soft-delete.</param>
    Task SoftDeleteClipsAsync(IEnumerable<Guid> clipIds);

    /// <summary>
    /// Restores soft-deleted clips by setting Del=false and moving to target collection.
    /// </summary>
    /// <param name="clipIds">Clips to restore.</param>
    /// <param name="targetCollectionId">Target collection for restored clips.</param>
    Task RestoreClipsAsync(IEnumerable<Guid> clipIds, Guid targetCollectionId);

    /// <summary>
    /// Converts a Files-type clip's HDROP data into plain text listing the file paths, switching
    /// its Type to Text. No-op (returns false) if the clip isn't found or isn't a Files clip.
    /// </summary>
    /// <param name="clipId">The clip's unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if converted successfully; otherwise, false.</returns>
    Task<bool> ConvertFilePointerToTextAsync(Guid clipId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies <paramref name="transform" /> to a clip's text and removes its other Formats, which would still hold the old
    /// text. Updates the clip's hash and size.
    /// </summary>
    /// <param name="clipId">The clip's unique identifier.</param>
    /// <param name="transform">The change to make to the text.</param>
    /// <param name="titleTransform">The change to make to the title, or null to leave it.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The changed clip, or null if the clip isn't found, is encrypted, or has no text.</returns>
    Task<Clip?> TransformTextAsync(Guid clipId, Func<string, string> transform, Func<string, string>? titleTransform, CancellationToken cancellationToken = default);

    /// <summary>
    /// Undoes a change to a clip's text: puts back the text, and the title unless it was changed again since. The clip's
    /// other Formats stay as they are.
    /// </summary>
    /// <param name="change">What the change replaced.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The changed clip, or null if the clip isn't found, is encrypted, or has no text.</returns>
    Task<Clip?> RestoreTextAsync(ClipTextChange change, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a clip to the top or bottom of its collection's manual sort order by adjusting SortKey
    /// beyond the current min/max of its sibling clips.
    /// </summary>
    /// <param name="clipId">The clip's unique identifier.</param>
    /// <param name="toTop">True to move to the top of the sort order; false to move to the bottom.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if moved successfully; otherwise, false.</returns>
    Task<bool> MoveClipSortOrderAsync(Guid clipId, bool toTop, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives clips the user moved in a list sorted by sort key the sort keys that keep them there.
    /// </summary>
    /// <param name="clipIds">Every clip of the list, in the order they are to have.</param>
    /// <param name="movedClipIds">The clips that were moved, which are next to each other in the list.</param>
    /// <param name="ascending">Whether the list shows the lowest sort key first.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task PlaceClipsInSortOrderAsync(IReadOnlyList<Guid> clipIds, IReadOnlyCollection<Guid> movedClipIds, bool ascending, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives clips new sort keys: <paramref name="start" /> for the first, and <paramref name="step" /> more for each one after it.
    /// </summary>
    /// <param name="clipIds">The clips, in order.</param>
    /// <param name="start">The first clip's sort key.</param>
    /// <param name="step">What to add from one clip to the next; it can be negative.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many clips were found and renumbered.</returns>
    /// <exception cref="OverflowException">The last sort key would be out of range. No clip is changed.</exception>
    Task<int> ResequenceSortKeysAsync(IReadOnlyList<Guid> clipIds, int start, int step, CancellationToken cancellationToken = default);
}
