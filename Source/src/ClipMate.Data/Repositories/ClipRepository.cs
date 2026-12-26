using System.Data;
using System.Text;
using System.Text.Json;
using ClipMate.Core.Helpers;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Search;
using ClipMate.Core.Repositories;
using ClipMate.Data.Dapper;
using ClipMate.Platform.Helpers;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClipMate.Data.Repositories;

/// <summary>
/// Entity Framework Core implementation of the clip repository.
/// Handles ClipMate storage architecture: Clip metadata + ClipData formats + BLOB content.
/// </summary>
public class ClipRepository : IClipRepository
{
    private static bool _dapperConfigured;
    private readonly ClipMateDbContext _context;
    private readonly ILogger<ClipRepository> _logger;

    public ClipRepository(ClipMateDbContext context, ILogger<ClipRepository> logger)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Configure Dapper once for GUID and DateTimeOffset handling
        if (_dapperConfigured)
            return;

        SqlMapper.AddTypeHandler(new GuidTypeHandler());
        SqlMapper.AddTypeHandler(new DateTimeOffsetTypeHandler());
        SqlMapper.RemoveTypeMap(typeof(Guid));
        SqlMapper.AddTypeMap(typeof(Guid), DbType.String);
        _dapperConfigured = true;
    }

    public async Task<Clip?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var clip = await _context.Clips
            .Where(p => !p.Del) // Exclude soft-deleted clips
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (clip != null)
            await LoadFormatFlagsAsync([clip], cancellationToken);

        return clip;
    }

    public async Task<IReadOnlyList<Clip>> GetByCollectionAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        // Fetch clips without ordering (SQLite doesn't support DateTimeOffset in ORDER BY)
        var clips = await _context.Clips
            .Where(p => p.CollectionId == collectionId && !p.Del)
            .ToListAsync(cancellationToken);

        // Sort in memory after fetching (by manual SortKey, which also correlates with capture order)
        clips = clips.OrderByDescending(p => p.SortKey).ToList();

        // Load format flags from ClipData table (not actual content)
        await LoadFormatFlagsAsync(clips, cancellationToken);

        return clips;
    }

    /// <inheritdoc />
    public Task<ClipPage> GetPageByCollectionAsync(Guid collectionId, int offset, int count, CancellationToken cancellationToken = default) =>
        GetPageAsync(NewestFirst(UndeletedClips().Where(p => p.CollectionId == collectionId)), offset, count, cancellationToken);

    /// <inheritdoc />
    public Task<ClipPage> GetPageByFolderAsync(Guid folderId, int offset, int count, CancellationToken cancellationToken = default) =>
        GetPageAsync(NewestFirst(UndeletedClips().Where(p => p.FolderId == folderId)), offset, count, cancellationToken);

    /// <inheritdoc />
    public Task<ClipPage> GetPageWithFoldersAsync(Guid collectionId, int offset, int count, CancellationToken cancellationToken = default)
    {
        // The folders of the collection at any depth (folders are collections with LmType = Folder)
        var folderIds = _context.Database.SqlQuery<Guid>($"""
            With Recursive Folders(Id) as (
                Select Id from Collections where ParentId = {collectionId} and LmType = {(int)CollectionLmType.Folder}
                Union
                Select Collections.Id from Collections join Folders on Collections.ParentId = Folders.Id
                where Collections.LmType = {(int)CollectionLmType.Folder})
            Select Id as Value from Folders
            """);

        // One condition, so a clip filed in a folder of the collection is listed once
        return GetPageAsync(NewestFirst(UndeletedClips().Where(p =>
                p.CollectionId == collectionId || (p.FolderId != null && folderIds.Contains(p.FolderId.Value)))),
            offset, count, cancellationToken);
    }

    /// <inheritdoc />
    public Task<ClipPage> GetDeletedPageAsync(int offset, int count, CancellationToken cancellationToken = default) =>
        GetPageAsync(_context.Clips
                .Where(p => p.Del)
                .OrderBy(p => p.DelDate == null)
                .ThenByDescending(p => p.DelDate)
                .ThenByDescending(p => p.SortKey)
                .ThenBy(p => p.Id),
            offset, count, cancellationToken);

    /// <summary>
    /// The clips not in the Trash, for a clip list query. Del is compared with a parameter: SQLite seeks the
    /// (CollectionId, Del, SortKey) and (FolderId, Del, SortKey) indexes on "Del = ?", but not on the "NOT Del" EF
    /// writes for <c>!p.Del</c>, and sorts the whole list instead.
    /// </summary>
    private IQueryable<Clip> UndeletedClips()
    {
        var deleted = false;
        return _context.Clips.Where(p => p.Del == deleted);
    }

    /// <summary>
    /// The rows to read for a page of <paramref name="count" /> clips that isn't counted: one more, which tells whether
    /// more follow (see <see cref="DropLookahead" />).
    /// </summary>
    private static int WithLookahead(int count) => count == int.MaxValue ? count : count + 1;

    /// <summary>
    /// Drops the extra row a page read with <see cref="WithLookahead" />, if it came.
    /// </summary>
    /// <returns>Whether more clips follow the page.</returns>
    private static bool DropLookahead(List<Clip> rows, int count)
    {
        if (rows.Count <= count)
            return false;

        rows.RemoveAt(rows.Count - 1);
        return true;
    }

    /// <summary>
    /// Orders clips for a clip list: SortKey descending (newest first), then ID.
    /// </summary>
    private static IOrderedQueryable<Clip> NewestFirst(IQueryable<Clip> query) =>
        query.OrderByDescending(p => p.SortKey).ThenBy(p => p.Id);

    /// <summary>
    /// Pages <paramref name="query" /> in the database, loading format flags for the page only, so the first page of a
    /// large list is quick. Only the first page (offset 0) counts the list, and only when it has more clips than the
    /// page; a later page reads one clip more than asked to learn whether more follow (<see cref="ClipPage.Uncounted" />).
    /// </summary>
    private async Task<ClipPage> GetPageAsync(IOrderedQueryable<Clip> query, int offset, int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        var clips = await query
            .Skip(offset)
            .Take(WithLookahead(count))
            .ToListAsync(cancellationToken);

        var hasMore = DropLookahead(clips, count);

        await LoadFormatFlagsAsync(clips, cancellationToken);
        if (offset > 0)
            return ClipPage.Uncounted(clips, offset, hasMore);

        var total = hasMore
            ? await query.CountAsync(cancellationToken)
            : clips.Count;

        return new ClipPage(clips, offset, total);
    }

    public async Task<IReadOnlyList<Clip>> GetFavoritesAsync(CancellationToken cancellationToken = default)
    {
        // Fetch clips without ordering (SQLite doesn't support DateTimeOffset in ORDER BY)
        var clips = await _context.Clips
            .Where(p => p.IsFavorite && !p.Del)
            .ToListAsync(cancellationToken);

        // Sort in memory after fetching (by manual SortKey, which also correlates with capture order)
        clips = clips.OrderByDescending(p => p.SortKey).ToList();

        // Load format flags from ClipData table (not actual content)
        await LoadFormatFlagsAsync(clips, cancellationToken);

        return clips;
    }

    public async Task<(Guid ClipId, string? Text)?> GetNewestPlainTextAsync(Guid collectionId,
        CancellationToken cancellationToken = default)
    {
        // Ordered in memory: SQLite can't ORDER BY a DateTimeOffset
        var captures = await _context.Clips
            .Where(p => p.CollectionId == collectionId && !p.Del)
            .Select(p => new { p.Id, p.CapturedAt })
            .ToListAsync(cancellationToken);

        if (captures.Count == 0)
            return null;

        var newestId = captures.MaxBy(p => p.CapturedAt)!.Id;

        var texts = await _context.ClipData
            .Where(p => p.ClipId == newestId && (p.Format == Formats.UnicodeText.Code || p.Format == Formats.Text.Code))
            .Join(_context.BlobTxt, data => data.Id, blob => blob.ClipDataId, (data, blob) => new { data.Format, blob.Data })
            .ToListAsync(cancellationToken);

        return (newestId,
            (texts.FirstOrDefault(p => p.Format == Formats.UnicodeText.Code) ?? texts.FirstOrDefault())?.Data);
    }

    public async Task<IReadOnlyList<Clip>> SearchAsync(string searchText, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(searchText))
            return new List<Clip>();

        // Fetch clips without ordering (SQLite doesn't support DateTimeOffset in ORDER BY)
        var clips = await _context.Clips
            .Where(p => !p.Del && EF.Functions.Like(p.TextContent ?? "", $"%{searchText}%"))
            .ToListAsync(cancellationToken);

        // Sort in memory after fetching
        clips = clips.OrderByDescending(p => p.CapturedAt).ToList();

        // Load format flags from ClipData table (not actual content)
        await LoadFormatFlagsAsync(clips, cancellationToken);

        return clips;
    }

    public async Task<Clip> CreateAsync(Clip clip, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clip);

        // Generate auto-increment SortKey for ClipMate 7.5 compatibility
        // Steps of 100 allow manual re-ordering between clips
        clip.SortKey = await GetNextSortKeyAsync(cancellationToken);

        // Set denormalized GUIDs for ClipMate 7.5 compatibility
        // CLIP_GUID = Clip.Id (already set)
        // COLL_GUID = CollectionId (denormalized for performance)
        if (clip.CollectionId != Guid.Empty)
        {
            // Store collection GUID in a way that matches ClipMate's COLL_GUID field
            // This would require adding a COLL_GUID navigation property, but for now
            // we'll rely on CollectionId FK
        }

        // Add the clip metadata
        _context.Clips.Add(clip);

        // Create ClipData entries and store in BLOB tables
        await ClipContentStorage.AddContentAsync(_context, clip, cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);

        // IMPORTANT: Load format flags to populate cached properties for UI display
        // This ensures new clips show checkboxes immediately without requiring a reload
        await LoadFormatFlagsAsync([clip], cancellationToken);

        return clip;
    }

    public async Task<bool> UpdateAsync(Clip clip, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clip);

        // Don't call Update if entity is already tracked - EF will auto-detect changes
        var entry = _context.Entry(clip);
        if (entry.State == EntityState.Detached)
            _context.Clips.Update(clip);

        await _context.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var clip = await _context.Clips.FindAsync([id], cancellationToken);

        if (clip == null)
            return false;

        // Soft delete (ClipMate style): the clip keeps its content in the Trash, so restoring it gives it back intact;
        // Empty Trash removes the content with the clip. One already there keeps the date its retention counts from.
        if (clip.Del && clip.DelDate != null)
            return true;

        clip.Del = true;
        clip.DelDate = DateTimeOffset.UtcNow;
        await _context.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<int> DeleteOlderThanAsync(DateTime cutoffDate, CancellationToken cancellationToken = default)
    {
        // Fetch all non-favorite clips without date filtering (SQLite doesn't support DateTimeOffset comparisons well)
        var allClips = await _context.Clips
            .Where(p => !p.IsFavorite)
            .ToListAsync(cancellationToken);

        // Filter by date in memory
        var clipsToDelete = allClips
            .Where(p => p.CapturedAt.DateTime < cutoffDate)
            .ToList();

        foreach (var item in clipsToDelete)
        {
            item.Del = true;
            item.DelDate = DateTimeOffset.Now;
        }

        await _context.SaveChangesAsync(cancellationToken);

        return clipsToDelete.Count;
    }

    /// <inheritdoc />
    public async Task<bool> ConvertFilePointerToTextAsync(Guid clipId, CancellationToken cancellationToken = default)
    {
        var clip = await _context.Clips.FirstOrDefaultAsync(p => p.Id == clipId && !p.Del, cancellationToken);
        if (clip == null || clip.Type != ClipType.Files)
            return false;

        var clipDataEntries = await _context.ClipData
            .Where(p => p.ClipId == clipId)
            .ToListAsync(cancellationToken);

        var hDropEntry = clipDataEntries.FirstOrDefault(p => p.Format == Formats.HDrop.Code || p.FormatName == Formats.HDrop.Name);
        var textEntry = clipDataEntries.FirstOrDefault(p => p.Format == Formats.UnicodeText.Code || p.Format == Formats.Text.Code
                                                                                                 || p.FormatName == Formats.UnicodeText.Name || p.FormatName == Formats.Text.Name);

        if (textEntry == null)
        {
            // No text blob captured yet (e.g. AutoExpandHdropFilePointers was off) - derive it from the HDROP file list.
            if (hDropEntry == null)
                return false;

            var blobBlob = await _context.BlobBlob.FirstOrDefaultAsync(p => p.ClipDataId == hDropEntry.Id, cancellationToken);
            if (blobBlob == null)
                return false;

            var filePathsJson = Encoding.UTF8.GetString(blobBlob.Data);
            var filePaths = JsonSerializer.Deserialize<List<string>>(filePathsJson) ?? [];
            var text = string.Join(Environment.NewLine, filePaths);

            var newClipData = new ClipData
            {
                Id = Guid.NewGuid(),
                ClipId = clipId,
                FormatName = Formats.UnicodeText.Name,
                Format = Formats.UnicodeText.Code,
                Size = text.Length * 2,
                StorageType = 1, // TEXT
            };

            _context.ClipData.Add(newClipData);
            _context.BlobTxt.Add(new BlobTxt
            {
                Id = Guid.NewGuid(),
                ClipDataId = newClipData.Id,
                ClipId = clipId,
                Data = text,
            });
        }

        // Remove the HDROP entry and the drop effect that went with it (each cascades to its BlobBlob row).
        if (hDropEntry != null)
            _context.ClipData.Remove(hDropEntry);

        _context.ClipData.RemoveRange(clipDataEntries.Where(p => p.FormatName == Formats.PreferredDropEffect.Name));

        clip.Type = ClipType.Text;

        await _context.SaveChangesAsync(cancellationToken);

        // Refresh cached format flags (HasFiles/HasText/IconGlyph) to reflect the new type immediately.
        await LoadFormatFlagsAsync([clip], cancellationToken);

        return true;
    }

    /// <inheritdoc />
    public Task<Clip?> TransformTextAsync(Guid clipId, Func<string, string> transform, Func<string, string>? titleTransform, CancellationToken cancellationToken = default) =>
        ChangeTextAsync(clipId, transform, titleTransform, false, cancellationToken);

    /// <inheritdoc />
    public Task<Clip?> RestoreTextAsync(ClipTextChange change, CancellationToken cancellationToken = default) =>
        ChangeTextAsync(change.ClipId, _ => change.PreviousText, p => p == change.ChangedTitle ? change.PreviousTitle ?? p : p, true, cancellationToken);

    private async Task<Clip?> ChangeTextAsync(Guid clipId,
        Func<string, string> transform,
        Func<string, string>? titleTransform,
        bool keepOtherFormats,
        CancellationToken cancellationToken)
    {
        var clip = await _context.Clips.FirstOrDefaultAsync(p => p.Id == clipId && !p.Del, cancellationToken);
        if (clip == null || clip.Encrypted)
            return null;

        var clipDataEntries = await _context.ClipData
            .Where(p => p.ClipId == clipId)
            .ToListAsync(cancellationToken);

        var textEntries = clipDataEntries
            .Where(p => p.StorageType == StorageType.Text && (p.Format == Formats.UnicodeText.Code || p.Format == Formats.Text.Code))
            .ToList();

        var textEntryIds = textEntries.Select(p => p.Id).ToList();
        var blobs = await _context.BlobTxt
            .Where(p => textEntryIds.Contains(p.ClipDataId))
            .ToListAsync(cancellationToken);

        if (blobs.Count == 0)
            return null;

        var previousTextSize = textEntries.Sum(p => p.Size);
        foreach (var blob in blobs)
        {
            blob.Data = transform(blob.Data);
            textEntries.First(p => p.Id == blob.ClipDataId).Size = blob.Data.Length * 2;
        }

        var hash = ContentHasher.HashText(blobs[0].Data);
        clip.ContentHash = hash;
        clip.Checksum = ContentHasher.Checksum(hash);
        if (keepOtherFormats)
            clip.Size += textEntries.Sum(p => p.Size) - previousTextSize;
        else
        {
            // Each removal cascades to its blob row
            _context.ClipData.RemoveRange(clipDataEntries.Except(textEntries));
            clip.Size = textEntries.Sum(p => p.Size);
            clip.Type = ClipType.Text;
        }

        clip.LastModified = DateTimeOffset.Now;
        if (clip.Title != null && titleTransform != null)
            clip.Title = titleTransform(clip.Title);

        await _context.SaveChangesAsync(cancellationToken);

        // Refresh cached format flags (HasFiles/HasText/IconGlyph) to reflect the removed formats immediately.
        await LoadFormatFlagsAsync([clip], cancellationToken);

        return clip;
    }

    /// <summary>
    /// The sort key for a new clip, above the clips added before it. The number of clips alone doesn't give one: it goes
    /// down as clips are deleted for good, and says nothing about clips imported with higher sort keys. The middle one of
    /// the last three added does, even when the user just gave one of them a very high or low sort key.
    /// </summary>
    private async Task<int> GetNextSortKeyAsync(CancellationToken cancellationToken)
    {
        const int step = 100;
        var clipCount = await _context.Clips.CountAsync(cancellationToken);
        var byCount = (clipCount + 1L) * step;

        var latest = await _context.Database
            .SqlQueryRaw<int>("SELECT SortKey AS Value FROM Clips ORDER BY rowid DESC LIMIT 3")
            .ToListAsync(cancellationToken);

        if (latest.Count < 3)
            return (int)byCount;

        latest.Sort();
        return (int)Math.Min(Math.Max(byCount, latest[1] + 2L * step), int.MaxValue);
    }

    /// <inheritdoc />
    public async Task<bool> MoveClipSortOrderAsync(Guid clipId, bool toTop, CancellationToken cancellationToken = default)
    {
        var clip = await _context.Clips.FirstOrDefaultAsync(p => p.Id == clipId && !p.Del, cancellationToken);
        if (clip == null)
            return false;

        var siblingKeys = await _context.Clips
            .Where(p => p.CollectionId == clip.CollectionId && !p.Del && p.Id != clipId)
            .Select(p => p.SortKey)
            .ToListAsync(cancellationToken);

        if (siblingKeys.Count == 0)
            return true; // Nothing to reorder against.

        // SortKey is displayed descending (matches insertion/CapturedAt order), so "top" is the max.
        clip.SortKey = toTop
            ? siblingKeys.Max() + 100
            : siblingKeys.Min() - 100;

        await _context.SaveChangesAsync(cancellationToken);

        return true;
    }

    /// <inheritdoc />
    public async Task PlaceClipsInSortOrderAsync(IReadOnlyList<Guid> clipIds, IReadOnlyCollection<Guid> movedClipIds, bool ascending,
        CancellationToken cancellationToken = default)
    {
        var clipsById = await _context.Clips
            .Where(p => clipIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        // A clip deleted since the list was shown has no place in it any more
        var clips = clipIds.Where(clipsById.ContainsKey).Select(p => clipsById[p]).ToList();
        var sortKeys = SortKeyPlacement.Place(
            clips.ConvertAll(p => p.SortKey),
            clips.ConvertAll(p => movedClipIds.Contains(p.Id)),
            ascending);

        for (var i = 0; i < clips.Count; i++)
            clips[i].SortKey = sortKeys[i];

        await _context.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<int> ResequenceSortKeysAsync(IReadOnlyList<Guid> clipIds, int start, int step, CancellationToken cancellationToken = default)
    {
        var sortKeys = new Dictionary<Guid, int>(clipIds.Count);
        for (var i = 0; i < clipIds.Count; i++)
            sortKeys[clipIds[i]] = checked((int)(start + (long)step * i));

        var clips = await _context.Clips
            .Where(p => clipIds.Contains(p.Id))
            .ToListAsync(cancellationToken);

        foreach (var clip in clips)
            clip.SortKey = sortKeys[clip.Id];

        await _context.SaveChangesAsync(cancellationToken);
        return clips.Count;
    }

    public async Task<IReadOnlyList<ClipData>> GetClipFormatsAsync(Guid clipId, CancellationToken cancellationToken = default)
    {
        return await _context.ClipData
            .Where(p => p.ClipId == clipId)
            .OrderBy(p => p.FormatName)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<Clip>> GetClipsInCollectionAsync(Guid collectionId) => GetByCollectionAsync(collectionId);

    /// <inheritdoc />
    public async Task MoveClipsToCollectionAsync(IEnumerable<Guid> clipIds, Guid targetCollectionId)
    {
        var ids = clipIds.ToList();
        if (ids.Count == 0)
            return;

        var clips = await _context.Clips
            .Where(p => ids.Contains(p.Id))
            .ToListAsync();

        foreach (var item in clips)
            item.CollectionId = targetCollectionId;

        await _context.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task DeleteClipsAsync(IEnumerable<Guid> clipIds)
    {
        var ids = clipIds.ToList();
        if (ids.Count == 0)
            return;

        foreach (var item in ids)
            await DeleteAsync(item);
    }

    public async Task SoftDeleteClipsAsync(IEnumerable<Guid> clipIds)
    {
        var ids = clipIds.ToList();
        if (ids.Count == 0)
            return;

        var clips = await _context.Clips
            .Where(p => ids.Contains(p.Id))
            .ToListAsync();

        foreach (var item in clips)
        {
            item.Del = true;
            item.DelDate = DateTimeOffset.Now;
        }

        await _context.SaveChangesAsync();
    }

    public async Task RestoreClipsAsync(IEnumerable<Guid> clipIds, Guid targetCollectionId)
    {
        var ids = clipIds.ToList();
        if (ids.Count == 0)
            return;

        var clips = await _context.Clips
            .Where(p => ids.Contains(p.Id))
            .ToListAsync();

        foreach (var item in clips)
        {
            item.Del = false;
            item.DelDate = null;
            item.CollectionId = targetCollectionId;
        }

        await _context.SaveChangesAsync();
    }

    public Task<IReadOnlyList<Clip>> ExecuteSqlQueryAsync(string sqlQuery, CancellationToken cancellationToken = default) =>
        QueryClipsAsync(sqlQuery, null, cancellationToken);

    public Task<IReadOnlyList<Clip>> ExecuteSqlQueryAsync(string sqlQuery, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        var dynamicParameters = new DynamicParameters();
        foreach (var item in parameters)
            dynamicParameters.Add(item.Key, item.Value);

        return QueryClipsAsync(sqlQuery, dynamicParameters, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<SearchMatches> ExecuteSearchQueryAsync(string sqlQuery, IReadOnlyDictionary<string, object?> parameters, int? maxResults,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);
        ArgumentNullException.ThrowIfNull(parameters);
        if (maxResults is < 0)
            throw new ArgumentOutOfRangeException(nameof(maxResults));

        cancellationToken.ThrowIfCancellationRequested();

        // Parameter values are deliberately not logged: they can contain clip search text.
        _logger.LogInformation("Executing search SQL query: {SqlQuery}", sqlQuery);

        var search = sqlQuery.Trim().TrimEnd(';');
        var dynamicParameters = new DynamicParameters();
        foreach (var item in parameters)
            dynamicParameters.Add(item.Key, item.Value);

        var connection = _context.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
            await _context.Database.OpenConnectionAsync(cancellationToken);

        try
        {
            // Stops a long query inside SQLite itself, not just between rows
            await using var interrupt = cancellationToken.Register(() =>
            {
                if (connection is SqliteConnection { Handle: { } handle })
                    SQLitePCL.raw.sqlite3_interrupt(handle);
            });

            var (clips, total) = await QueryPageAsync(connection, search, dynamicParameters, 0, maxResults, cancellationToken);
            return new SearchMatches(clips, total);
        }
        catch (SqliteException ex) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("The search was cancelled.", ex, cancellationToken);
        }
        finally
        {
            if (opened)
                await _context.Database.CloseConnectionAsync();
        }
    }

    /// <inheritdoc />
    public async Task<ClipPage> ExecuteSqlPageAsync(string sqlQuery, int offset, int count, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        _logger.LogInformation("Executing collection SQL query: {SqlQuery}", sqlQuery);

        var connection = _context.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
            await _context.Database.OpenConnectionAsync(cancellationToken);

        try
        {
            var query = sqlQuery.Trim().TrimEnd(';');
            if (offset == 0)
            {
                var (clips, total) = await QueryPageAsync(connection, query, new DynamicParameters(), offset, count, cancellationToken);
                return new ClipPage(clips, offset, total);
            }

            // A later page isn't counted: one clip more than asked tells whether more follow
            var rows = (await connection.QueryAsync<Clip>(new CommandDefinition(
                $"Select Matches.* from ({query}\n) as Matches\nOrder By Matches.SortKey Desc, Matches.ID\nLimit @PageLimit Offset @PageOffset",
                new { PageLimit = WithLookahead(count), PageOffset = offset }, cancellationToken: cancellationToken))).ToList();

            var hasMore = DropLookahead(rows, count);

            if (rows.Count > 0)
                await LoadFormatFlagsAsync(rows, cancellationToken);

            return ClipPage.Uncounted(rows, offset, hasMore);
        }
        finally
        {
            if (opened)
                await _context.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// Runs <paramref name="query" /> (a single SELECT) once, as a subquery ordered newest first (SortKey descending, then
    /// ID), and returns the rows from <paramref name="offset" />, at most <paramref name="limit" /> of them (all if
    /// <c>null</c>), with the total row count counted in the same pass. Only when that page is empty although rows may
    /// exist (an offset past the first row, or a limit of zero) is the query counted separately. A later page of a clip
    /// list doesn't come here: it isn't counted (see <see cref="ExecuteSqlPageAsync" />).
    /// </summary>
    private async Task<(List<Clip> Clips, int Total)> QueryPageAsync(IDbConnection connection, string query, DynamicParameters parameters,
        int offset, int? limit, CancellationToken cancellationToken)
    {
        parameters.Add("PageOffset", offset);
        parameters.Add("PageLimit", limit ?? -1); // SQLite: a negative LIMIT means no limit

        long total = 0;
        var clips = (await connection.QueryAsync<Clip, long, Clip>(new CommandDefinition(
                $"Select Matches.*, COUNT(*) Over () as MatchCount from ({query}\n) as Matches\nOrder By Matches.SortKey Desc, Matches.ID\nLimit @PageLimit Offset @PageOffset",
                parameters, cancellationToken: cancellationToken),
            (clip, count) =>
            {
                total = count;
                return clip;
            },
            "MatchCount")).ToList();

        if (clips.Count == 0 && (offset > 0 || limit == 0))
            total = await connection.ExecuteScalarAsync<long>(new CommandDefinition($"Select COUNT(*) from ({query}\n)", parameters,
                cancellationToken: cancellationToken));

        if (clips.Count > 0)
            await LoadFormatFlagsAsync(clips, cancellationToken);

        return (clips, (int)Math.Min(total, int.MaxValue));
    }

    private async Task<IReadOnlyList<Clip>> QueryClipsAsync(string sqlQuery, DynamicParameters? parameters, CancellationToken cancellationToken)
    {
        // Parameter values are deliberately not logged: they can contain clip search text.
        _logger.LogInformation("Executing search SQL query: {SqlQuery}", sqlQuery);

        // Use Dapper for flexible raw SQL support (handles SELECT *, implicit joins, custom functions)
        var connection = _context.Database.GetDbConnection();
        var command = new CommandDefinition(sqlQuery, parameters, cancellationToken: cancellationToken);
        var clips = (await connection.QueryAsync<Clip>(command)).ToList();

        // Load format flags for the results
        if (clips.Count > 0)
            await LoadFormatFlagsAsync(clips, cancellationToken);

        return clips;
    }

    public async Task<IEnumerable<Clip>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        // Fetch clips without ordering (SQLite doesn't support DateTimeOffset in ORDER BY)
        var clips = await _context.Clips
            .ToListAsync(cancellationToken);

        // Sort in memory after fetching (by manual SortKey, which also correlates with capture order)
        clips = clips.OrderByDescending(p => p.SortKey).ToList();

        await LoadFormatFlagsAsync(clips, cancellationToken);

        return clips;
    }

    public async Task<IEnumerable<Clip>> GetByTypeAsync(ClipType type, CancellationToken cancellationToken = default)
    {
        // Fetch clips without ordering (SQLite doesn't support DateTimeOffset in ORDER BY)
        var clips = await _context.Clips
            .Where(p => p.Type == type)
            .ToListAsync(cancellationToken);

        // Sort in memory after fetching (by manual SortKey, which also correlates with capture order)
        clips = clips.OrderByDescending(p => p.SortKey).ToList();

        await LoadFormatFlagsAsync(clips, cancellationToken);

        return clips;
    }

    public async Task<IReadOnlyList<Clip>> GetPinnedAsync(CancellationToken cancellationToken = default)
    {
        // Fetch clips without ordering (SQLite doesn't support DateTimeOffset in ORDER BY)
        var clips = await _context.Clips
            .Where(p => p.Label == "Pinned" && !p.Del)
            .ToListAsync(cancellationToken);

        // Sort in memory after fetching (by manual SortKey, which also correlates with capture order)
        clips = clips.OrderByDescending(p => p.SortKey).ToList();

        // Load format flags from ClipData table (not actual content)
        await LoadFormatFlagsAsync(clips, cancellationToken);

        return clips;
    }

    /// <summary>
    /// Helper to get registered clipboard format IDs (approximation for now).
    /// In real implementation, would call Win32 RegisterClipboardFormat.
    /// </summary>
    private static int RegisterClipboardFormat(string formatName)
    {
        // Standard format codes (approximation)
        return formatName switch
        {
            "Rich Text Format" => Formats.RichText.Code,
            "HTML Format" => Formats.Html.Code,
            var _ => 0x00FF, // Custom format
        };
    }

    public async Task<Clip> AddAsync(Clip clip, CancellationToken cancellationToken = default)
        => await CreateAsync(clip, cancellationToken);

    public async Task<long> GetCountAsync(CancellationToken cancellationToken = default)
        => await _context.Clips
            .Where(p => !p.Del)
            .LongCountAsync(cancellationToken);

    /// <summary>
    /// Loads format availability flags for a list of clips by checking ClipData table.
    /// Directly queries and aggregates format information to populate transient properties.
    /// This is much faster than loading actual content from BLOB tables.
    /// </summary>
    private async Task LoadFormatFlagsAsync(IEnumerable<Clip> clips, CancellationToken cancellationToken)
    {
        var clipsList = clips.ToList();

        if (clipsList.Count == 0)
            return;

        var clipIds = clipsList.Select(p => p.Id).ToList();

        // Query ClipData and aggregate format flags by ClipId in a single database query
        var formatFlags = await _context.ClipData
            .Where(p => clipIds.Contains(p.ClipId))
            .GroupBy(p => p.ClipId)
            .Select(p => new
            {
                ClipId = p.Key,
                HasText = p.Any(cd => cd.Format == Formats.Text.Code || cd.Format == Formats.UnicodeText.Code || cd.FormatName == Formats.Text.Name || cd.FormatName == Formats.UnicodeText.Name),
                HasRtf = p.Any(cd => cd.FormatName == "CF_RTF" || cd.Format == Formats.RichText.Code),
                HasHtml = p.Any(cd => cd.FormatName == Formats.Html.Name || cd.Format == Formats.Html.Code || cd.Format == Formats.HtmlAlt.Code),
                HasBitmap = p.Any(cd => cd.Format == Formats.Bitmap.Code || cd.Format == Formats.Dib.Code || cd.FormatName == Formats.Bitmap.Name || cd.FormatName == Formats.Dib.Name),
                HasFiles = p.Any(cd => cd.Format == Formats.HDrop.Code || cd.FormatName == Formats.HDrop.Name),
                FormatNames = string.Join(", ", p.Select(cd => cd.FormatName)),
            })
            .ToListAsync(cancellationToken);

        _logger.LogDebug("LoadFormatFlagsAsync: Loaded format flags for {ClipCount} clips from ClipData", formatFlags.Count);

        var formatFlagsDict = formatFlags.ToDictionary(p => p.ClipId);

        // Apply format flags to clips
        foreach (var item in clipsList)
        {
            if (formatFlagsDict.TryGetValue(item.Id, out var flags))
            {
                // Set format flags directly
                item.HasText = flags.HasText;
                item.HasRtf = flags.HasRtf;
                item.HasHtml = flags.HasHtml;
                item.HasBitmap = flags.HasBitmap;
                item.HasFiles = flags.HasFiles;

                // Pre-compute and cache the icon string
                var icons = new List<string>();
                if (item.Macro)
                    icons.Add("⌨");

                if (flags.HasBitmap)
                    icons.Add("🖼");

                if (flags.HasRtf)
                    icons.Add("🅰");

                if (flags.HasHtml)
                    icons.Add("🌐");

                if (flags.HasFiles)
                    icons.Add("📁");

                if (flags.HasText)
                    icons.Add("📄");

                // Add lock icon prefix for encrypted clips
                var lockIcon = item.Encrypted
                    ? item.IsDecrypted
                        ? "🔓"
                        : "🔒"
                    : string.Empty;

                item.IconGlyph = icons.Count > 0
                    ? lockIcon + string.Join("", icons)
                    : lockIcon + "❓";

                _logger.LogDebug("Clip {ClipId}: Formats loaded - {FormatNames}, Icon: {Icon}", item.Id, flags.FormatNames, item.IconGlyph);
            }
            else
            {
                _logger.LogDebug("Clip {ClipId}: No ClipData found, using Type={ClipType} fallback", item.Id, item.Type);

                // Fallback for clips created before ClipData implementation
                switch (item.Type)
                {
                    case ClipType.Text:
                        item.HasText = true;
                        item.IconGlyph = item.Macro
                            ? "⌨📄"
                            : "📄";

                        break;
                    case ClipType.Image:
                        item.HasBitmap = true;
                        item.IconGlyph = item.Macro
                            ? "⌨🖼"
                            : "🖼";

                        break;
                    case ClipType.Files:
                        item.HasFiles = true;
                        item.IconGlyph = item.Macro
                            ? "⌨📁"
                            : "📁";

                        break;
                    default:
                        item.IconGlyph = "❓";
                        break;
                }

                // Add lock icon prefix for encrypted clips
                if (item.Encrypted)
                {
                    var lockIcon = item.IsDecrypted
                        ? "🔓"
                        : "🔒";

                    item.IconGlyph = lockIcon + item.IconGlyph;
                }
            }
        }
    }

}
