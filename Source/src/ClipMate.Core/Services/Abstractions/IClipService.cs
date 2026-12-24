using ClipMate.Core.Models;
using ClipMate.Core.ValueObjects;

namespace ClipMate.Core.Services.Abstractions;

/// <summary>
/// Service for managing clips (CRUD operations, history management).
/// Supports multi-database operations via database key parameters.
/// </summary>
public interface IClipService
{
    /// <summary>
    /// Event raised when a new clip is added to the database.
    /// </summary>
    event EventHandler<Clip>? ClipAdded;

    /// <summary>
    /// Gets a clip by ID from the specified database.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="id">The clip ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The clip if found; otherwise, null.</returns>
    Task<Clip?> GetByIdAsync(string databaseKey, Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets clips in a collection from the specified database.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="collectionId">The collection ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of clips in the collection.</returns>
    Task<IReadOnlyList<Clip>> GetByCollectionAsync(string databaseKey, Guid collectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets favorite clips from the specified database.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of favorite clips.</returns>
    Task<IReadOnlyList<Clip>> GetFavoritesAsync(string databaseKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets distinct format names from all clip data in the specified database.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of distinct format names, ordered alphabetically.</returns>
    Task<IReadOnlyList<string>> GetDistinctFormatsAsync(string databaseKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new clip in the specified database.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clip">The clip to create.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created clip with generated ID.</returns>
    Task<Clip> CreateAsync(string databaseKey, Clip clip, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing clip in the specified database.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clip">The clip to update.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task UpdateAsync(string databaseKey, Clip clip, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a clip from the specified database.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="id">The clip ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task DeleteAsync(string databaseKey, Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes clips older than the specified date from the specified database.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="olderThan">Delete clips captured before this date.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of clips deleted.</returns>
    Task<int> DeleteOlderThanAsync(string databaseKey, DateTime olderThan, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the clipboard format data for a clip from the specified database.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipId">The clip ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of clipboard formats stored for the clip.</returns>
    Task<IReadOnlyList<ClipData>> GetClipFormatsAsync(string databaseKey, Guid clipId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Copies a clip to a different collection within the same database.
    /// Creates a new clip with same content in target collection.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="sourceClipId">The source clip ID to copy from.</param>
    /// <param name="targetCollectionId">The target collection ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newly created clip copy.</returns>
    Task<Clip> CopyClipAsync(string databaseKey, Guid sourceClipId, Guid targetCollectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a clip to a different collection within the same database.
    /// Updates the clip's collection ID.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipId">The clip ID to move.</param>
    /// <param name="targetCollectionId">The target collection ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if moved successfully; otherwise, false.</returns>
    Task<bool> MoveClipAsync(string databaseKey, Guid clipId, Guid targetCollectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves multiple clips to a different collection within the same database.
    /// Updates each clip's collection ID.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipIds">The clip IDs to move.</param>
    /// <param name="targetCollectionId">The target collection ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task MoveClipsToCollectionAsync(string databaseKey, List<Guid> clipIds, Guid targetCollectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Soft-deletes multiple clips by setting Del=true (moves to Trashcan).
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipIds">The clip IDs to soft-delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SoftDeleteClipsAsync(string databaseKey, List<Guid> clipIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Restores clips from Trashcan by setting Del=false and moving to target collection.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipIds">The clip IDs to restore.</param>
    /// <param name="targetCollectionId">The target collection ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task RestoreClipsAsync(string databaseKey, List<Guid> clipIds, Guid targetCollectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Copies a clip from one database to another database.
    /// Creates a new clip with same content in the target database and collection.
    /// </summary>
    /// <param name="sourceDatabaseKey">The source database key (path).</param>
    /// <param name="sourceClipId">The source clip ID to copy from.</param>
    /// <param name="targetDatabaseKey">The target database key (path).</param>
    /// <param name="targetCollectionId">The target collection ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newly created clip copy in the target database.</returns>
    Task<Clip> CopyClipCrossDatabaseAsync(string sourceDatabaseKey, Guid sourceClipId, string targetDatabaseKey, Guid targetCollectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Copy to local: stores a clip from any Database (usually a Remote Database) as a new, independent clip in a
    /// local collection, with all its formats and metadata. The copy gets a new ID and nothing links it to the
    /// original, so later changes on the Peer never affect it. An encrypted clip is copied as stored (still
    /// encrypted), so it decrypts locally with the same passphrase.
    /// </summary>
    /// <param name="sourceDatabaseKey">The database key of the clip's Database, or the routing key of a Remote Database.</param>
    /// <param name="sourceClipId">The clip to copy.</param>
    /// <param name="targetDatabaseKey">The database key of the local Database to copy into. Never a Remote Database.</param>
    /// <param name="targetCollectionId">The local collection to copy into.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new local clip.</returns>
    /// <exception cref="InvalidOperationException">The target is a Remote Database, or the source clip no longer exists.</exception>
    /// <exception cref="DatabaseUnavailableException">The Remote Database cannot be read right now.</exception>
    Task<Clip> CopyToLocalAsync(string sourceDatabaseKey, Guid sourceClipId, string targetDatabaseKey, Guid targetCollectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a clip from one database to another database.
    /// Creates a copy in the target database and deletes the original.
    /// </summary>
    /// <param name="sourceDatabaseKey">The source database key (path).</param>
    /// <param name="sourceClipId">The source clip ID to move.</param>
    /// <param name="targetDatabaseKey">The target database key (path).</param>
    /// <param name="targetCollectionId">The target collection ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newly created clip in the target database.</returns>
    Task<Clip> MoveClipCrossDatabaseAsync(string sourceDatabaseKey, Guid sourceClipId, string targetDatabaseKey, Guid targetCollectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a raw SQL query for virtual/smart collections.
    /// Replaces placeholders (#DATE#, #DATEMINUSLIMIT#, etc.) with actual values before execution.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="sqlQuery">The SQL query with placeholders.</param>
    /// <param name="retentionLimit">The retention limit for #DATEMINUSLIMIT# calculations (in days).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of clips matching the query.</returns>
    Task<IReadOnlyList<Clip>> ExecuteSqlQueryAsync(string databaseKey, string sqlQuery, int retentionLimit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a virtual/smart collection's SQL query for one page of its clips, newest first, with the total number of
    /// clips it returns. Replaces placeholders exactly as <see cref="ExecuteSqlQueryAsync" /> does, then pages the query in
    /// SQL so only that page is read.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="sqlQuery">The SQL query with placeholders.</param>
    /// <param name="retentionLimit">The retention limit for #DATEMINUSLIMIT# calculations (in days).</param>
    /// <param name="offset">How many clips to skip.</param>
    /// <param name="count">The most clips to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ClipPage> ExecuteSqlQueryPageAsync(string databaseKey, string sqlQuery, int retentionLimit, int offset, int count,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads blob data (TextContent, ImageData, etc.) for a clip from the specified database.
    /// This populates the transient content properties that are not stored in the Clips table.
    /// An Encrypted Clip gets its decrypted content while it is unlocked, and none while it is locked.
    /// Use this before exporting or when full content is needed without setting the clipboard.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clip">The clip to load content for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task LoadBlobDataAsync(string databaseKey, Clip clip, CancellationToken cancellationToken = default);

    /// <summary>
    /// Encrypts multiple clips with the provided encryption key.
    /// Only TEXT clips are supported. Strips non-TEXT ClipData entries and encrypts BLOBs.
    /// Sets generic "This clip is encrypted - unable to display." title unless CustomTitle is set.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipIds">The clip IDs to encrypt.</param>
    /// <param name="encryptionKey">The encryption key to use.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of clips successfully encrypted.</returns>
    Task<int> EncryptClipsAsync(string databaseKey, IReadOnlyList<Guid> clipIds, EncryptionKey encryptionKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves an edit of an encrypted clip's text, which stays encrypted with the same passphrase.
    /// </summary>
    /// <param name="databaseKey">The database configuration key.</param>
    /// <param name="clipId">The encrypted clip.</param>
    /// <param name="clipDataId">The text format that was edited.</param>
    /// <param name="text">The new text, not encrypted.</param>
    /// <param name="title">The new title, not encrypted, or null to keep the one it has. A custom title is always kept.</param>
    /// <param name="encryptionKey">The passphrase the clip is encrypted with.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="InvalidOperationException">The clip can't be saved encrypted; nothing was changed.</exception>
    /// <exception cref="System.Security.Cryptography.CryptographicException">The passphrase is wrong; nothing was changed.</exception>
    Task SaveEncryptedTextAsync(string databaseKey, Guid clipId, Guid clipDataId, string text, string? title, EncryptionKey encryptionKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Shows each encrypted clip as it is now: unlocked, with its decrypted title, while its content is decrypted in memory,
    /// otherwise locked. Clips read from a Database always look locked, so this is for every clip about to be shown.
    /// </summary>
    /// <param name="clips">The clips; those that aren't encrypted are left alone.</param>
    void ShowLockState(IEnumerable<Clip> clips);

    /// <summary>
    /// Starts the time an unlocked clip stays unlocked again. Does nothing if the clip is locked.
    /// </summary>
    /// <param name="clipId">The clip.</param>
    /// <param name="minutes">The minutes it stays unlocked, or null until ClipMate shuts down.</param>
    void KeepUnlocked(Guid clipId, int? minutes);

    /// <summary>
    /// Decrypts multiple clips with the provided encryption key.
    /// Can be used for temporary decryption (viewing) or permanent decryption (manual decrypt).
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipIds">The clip IDs to decrypt.</param>
    /// <param name="encryptionKey">The encryption key to use for decryption.</param>
    /// <param name="isPermanent">
    /// If true, permanently decrypts (clears Encrypted flag). If false, temporarily decrypts for
    /// viewing only.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of clips successfully decrypted.</returns>
    Task<int> DecryptClipsAsync(string databaseKey, IReadOnlyList<Guid> clipIds, EncryptionKey encryptionKey, bool isPermanent = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Decrypts multiple clips with the provided encryption key.
    /// Can be used for temporary decryption (viewing) or permanent decryption (manual decrypt).
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clip">The clip to decrypt.</param>
    /// <param name="encryptionKey">The encryption key to use for decryption.</param>
    /// <param name="isPermanent">
    /// If true, permanently decrypts (clears Encrypted flag). If false, temporarily decrypts for
    /// viewing only.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of clips successfully decrypted.</returns>
    Task<bool> DecryptClipAsync(string databaseKey, Clip clip, EncryptionKey encryptionKey, bool isPermanent = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks decrypted clips by clearing decrypted BLOB cache.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipIds">Optional list of specific clip IDs to lock. If null/empty, locks all cached clips.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of clip IDs that were locked.</returns>
    Task<IReadOnlyList<Guid>> LockClipsAsync(string databaseKey, IReadOnlyList<Guid>? clipIds = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// A copy of the clip with its content as it is stored: an Encrypted Clip's content and title stay encrypted, even
    /// while it is unlocked. For an XML export, which the same passphrase opens again after an import.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clip">The clip to copy; it isn't changed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Clip> GetStoredCopyAsync(string databaseKey, Clip clip, CancellationToken cancellationToken = default);

    /// <summary>
    /// Converts a Files-type clip's HDROP data into plain text listing the file paths, switching
    /// its Type to Text. No-op (returns false) if the clip isn't found or isn't a Files clip.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipId">The clip ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if converted successfully; otherwise, false.</returns>
    Task<bool> ConvertFilePointerToTextAsync(string databaseKey, Guid clipId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies <paramref name="transform" /> to a clip's text and removes its other Formats, which would still hold the old
    /// text. Updates the clip's hash and size.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipId">The clip ID.</param>
    /// <param name="transform">The change to make to the text.</param>
    /// <param name="titleTransform">The change to make to the title, or null to leave it.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The changed clip, or null if the clip isn't found, is encrypted, or has no text.</returns>
    Task<Clip?> TransformTextAsync(string databaseKey, Guid clipId, Func<string, string> transform, Func<string, string>? titleTransform, CancellationToken cancellationToken = default);

    /// <summary>
    /// Undoes a change to a clip's text: puts back the text, and the title unless it was changed again since. The clip's
    /// other Formats stay as they are.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="change">What the change replaced.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The changed clip, or null if the clip isn't found, is encrypted, or has no text.</returns>
    Task<Clip?> RestoreTextAsync(string databaseKey, ClipTextChange change, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a clip to the top or bottom of its collection's manual sort order.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipId">The clip ID.</param>
    /// <param name="toTop">True to move to the top of the sort order; false to move to the bottom.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if moved successfully; otherwise, false.</returns>
    Task<bool> MoveClipSortOrderAsync(string databaseKey, Guid clipId, bool toTop, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives clips the user moved in a list sorted by sort key the sort keys that keep them there.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipIds">Every clip of the list, in the order they are to have.</param>
    /// <param name="movedClipIds">The clips that were moved, which are next to each other in the list.</param>
    /// <param name="ascending">Whether the list shows the lowest sort key first.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task PlaceClipsInSortOrderAsync(string databaseKey, IReadOnlyList<Guid> clipIds, IReadOnlyCollection<Guid> movedClipIds, bool ascending, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives clips new sort keys: <paramref name="start" /> for the first, and <paramref name="step" /> more for each one after it.
    /// </summary>
    /// <param name="databaseKey">The database key (path).</param>
    /// <param name="clipIds">The clips, in order.</param>
    /// <param name="start">The first clip's sort key.</param>
    /// <param name="step">What to add from one clip to the next; it can be negative.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many clips were found and renumbered.</returns>
    /// <exception cref="OverflowException">The last sort key would be out of range. No clip is changed.</exception>
    Task<int> ResequenceSortKeysAsync(string databaseKey, IReadOnlyList<Guid> clipIds, int start, int step, CancellationToken cancellationToken = default);
}
