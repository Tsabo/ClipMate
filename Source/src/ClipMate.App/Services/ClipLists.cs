using ClipMate.App.ViewModels;
using ClipMate.Core.Models;

namespace ClipMate.App.Services;

/// <summary>
/// The clip lists and which of them is in use: the one commands, hotkeys and QuickPaste act on. A command reads
/// <see cref="Current" /> once, when it starts, so that using the other list meanwhile can't change what it acts on.
/// </summary>
public sealed class ClipLists
{
    /// <summary>
    /// Creates the lists, with the main one in use.
    /// </summary>
    /// <param name="main">The list that shows the active collection, in Explorer and at the top of Classic.</param>
    /// <param name="second">Classic's second list, if there is one.</param>
    public ClipLists(ClipListViewModel main, ClipListViewModel? second = null)
    {
        Main = main ?? throw new ArgumentNullException(nameof(main));
        Second = second;
        Current = Main;
        if (Second != null)
            Second.IsInUse = false;
    }

    /// <summary>
    /// Raised on the UI thread when another list is in use.
    /// </summary>
    public event EventHandler? CurrentChanged;

    /// <summary>
    /// Gets the list that shows the active collection.
    /// </summary>
    public ClipListViewModel Main { get; }

    /// <summary>
    /// Gets Classic's second list.
    /// </summary>
    public ClipListViewModel? Second { get; }

    /// <summary>
    /// Gets the list in use.
    /// </summary>
    public ClipListViewModel Current { get; private set; }

    /// <summary>
    /// Gets every list.
    /// </summary>
    public IEnumerable<ClipListViewModel> All => Second == null
        ? [Main]
        : [Main, Second];

    /// <summary>
    /// Makes a list the one in use, and shows its clip in the preview. The clipboard keeps what it has.
    /// </summary>
    /// <returns>Whether another list was in use.</returns>
    public bool Use(ClipListViewModel list)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list == Current)
            return false;

        Current.IsInUse = false;
        Current = list;
        list.IsInUse = true;
        CurrentChanged?.Invoke(this, EventArgs.Empty);
        list.AnnounceSelection();
        return true;
    }

    /// <summary>
    /// A clip as each list that shows it has it: every list loads its own copy.
    /// </summary>
    public IReadOnlyList<Clip> Find(string? databaseKey, Guid clipId) => All
        .Where(p => string.Equals(p.CurrentDatabaseKey, databaseKey, StringComparison.OrdinalIgnoreCase))
        .Select(p => p.Clips.FirstOrDefault(c => c.Id == clipId))
        .OfType<Clip>()
        .ToList();
}
