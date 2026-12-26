using ClipMate.App.ViewModels;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Platform.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;

namespace ClipMate.App.Services;

/// <summary>
/// The clip lists and which of them is in use: the one commands, hotkeys and QuickPaste act on. A command reads
/// <see cref="Current" /> once, when it starts, so that using the other list meanwhile can't change what it acts on.
/// </summary>
public sealed class ClipLists : ObservableObject,
    IRecipient<ClipAddedEvent>,
    IRecipient<CollectionNodeSelectedEvent>,
    IRecipient<RemoteDatabaseNodeSelectedEvent>,
    IRecipient<SearchResultsSelectedEvent>,
    IRecipient<RemoteSearchResultsSelectedEvent>,
    IRecipient<ReloadClipsRequestedEvent>,
    IRecipient<ClipsDeletedEvent>,
    IRecipient<TrashPurgedEvent>
{
    /// <summary>
    /// Creates the lists, with the main one in use.
    /// </summary>
    /// <param name="main">The list that shows the active collection, in Explorer and at the top of Classic.</param>
    /// <param name="messenger">The messenger.</param>
    /// <param name="second">Classic's second list, if there is one.</param>
    public ClipLists(ClipListViewModel main, IMessenger messenger, ClipListViewModel? second = null)
    {
        ArgumentNullException.ThrowIfNull(messenger);
        Main = main ?? throw new ArgumentNullException(nameof(main));
        Second = second;
        Current = Main;
        if (Second != null)
            Second.IsInUse = false;

        messenger.RegisterAll(this);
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
    public ClipListViewModel Current { get; private set => SetProperty(ref field, value); }

    /// <summary>
    /// Gets every list.
    /// </summary>
    public IEnumerable<ClipListViewModel> All => Second == null
        ? [Main]
        : [Main, Second];

    /// <summary>
    /// Makes a list the one in use, and shows its clip in the preview. The clipboard keeps what it has, and a locked clip
    /// stays locked.
    /// </summary>
    /// <returns>Whether another list was in use.</returns>
    public bool Use(ClipListViewModel list)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list == Current)
            return false;

        Current.IsInUse = false;
        list.IsInUse = true;
        Current = list;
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

    /// <summary>
    /// Loads the lists other than <paramref name="list" /> again, keeping what is selected in them.
    /// </summary>
    public async Task RefreshOthersAsync(ClipListViewModel list)
    {
        foreach (var item in All.Where(p => p != list))
            await item.RefreshKeepingSelectionAsync();
    }

    /// <summary>
    /// A capture becomes the Current Clip and goes to the main list, unless the user is in the second one.
    /// </summary>
    public void Receive(ClipAddedEvent message)
    {
        if (message.Captured)
            UiThread.Run(() =>
            {
                if (Second?.HasKeyboardFocus != true)
                    Use(Main);
            });
    }

    /// <summary>
    /// The user picked what the main list shows, so that is the list they are after.
    /// </summary>
    public void Receive(CollectionNodeSelectedEvent message) => Use(Main);

    /// <summary>
    /// See <see cref="Receive(CollectionNodeSelectedEvent)" />.
    /// </summary>
    public void Receive(RemoteDatabaseNodeSelectedEvent message) => Use(Main);

    /// <summary>
    /// See <see cref="Receive(CollectionNodeSelectedEvent)" />.
    /// </summary>
    public void Receive(SearchResultsSelectedEvent message) => Use(Main);

    /// <summary>
    /// See <see cref="Receive(CollectionNodeSelectedEvent)" />.
    /// </summary>
    public void Receive(RemoteSearchResultsSelectedEvent message) => Use(Main);

    /// <summary>
    /// Clips deleted from one list go to the Trash, which the other one may show.
    /// </summary>
    public async void Receive(ClipsDeletedEvent message)
    {
        foreach (var item in All.Where(p => p != Current && p.ShowsTrash).ToList())
            await item.RefreshKeepingSelectionAsync();
    }

    /// <summary>
    /// The clips removed for good are still in the lists that show a Trashcan. Purging runs on a background thread.
    /// </summary>
    public void Receive(TrashPurgedEvent message) => UiThread.Run(async () =>
    {
        foreach (var item in All.Where(p => p.ShowsTrash).ToList())
            await item.RefreshKeepingSelectionAsync();
    });

    /// <summary>
    /// Loads the lists again after a command changed clips. The other list keeps its selection, which the command had
    /// nothing to do with.
    /// </summary>
    public async void Receive(ReloadClipsRequestedEvent message)
    {
        var current = Current;
        await Task.WhenAll(current.RefreshAsync(), RefreshOthersAsync(current));
    }
}
