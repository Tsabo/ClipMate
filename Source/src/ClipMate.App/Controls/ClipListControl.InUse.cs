using System.Windows;
using System.Windows.Input;
using ClipMate.App.Helpers;
using ClipMate.App.Models;
using ClipMate.App.Models.TreeNodes;
using ClipMate.App.Services;
using ClipMate.App.ViewModels;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Application = System.Windows.Application;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;

namespace ClipMate.App.Controls;

/// <summary>
/// Which of two clip lists is in use, and dropping one list's clips on the other.
/// </summary>
public partial class ClipListControl
{
    private ClipLists? _clipLists;

    /// <summary>
    /// Raised when the keyboard went back to this list, after a menu closed or the window became active, although the
    /// other one is in use.
    /// </summary>
    public event EventHandler? FocusReturned;

    /// <summary>
    /// Gets or sets whether the list takes the keyboard when it is first shown.
    /// </summary>
    public bool TakesFocusWhenLoaded { get; set; } = true;

    private void InitializeInUse(IServiceProvider services)
    {
        _clipLists = services.GetService<ClipLists>();
        PreviewMouseDown += OnPreviewMouseDown;
        GotKeyboardFocus += OnGotKeyboardFocus;
        IsKeyboardFocusWithinChanged += (_, _) =>
        {
            if (GetClipListViewModel() is { } list)
                list.HasKeyboardFocus = IsKeyboardFocusWithin;
        };

        // Before the grid, which knows nothing of the other list
        AllowDrop = true;
        PreviewDragEnter += OnPreviewDragOver;
        PreviewDragOver += OnPreviewDragOver;
        PreviewDrop += OnPreviewDrop;
    }

    /// <summary>
    /// Sends a command from this list's menu or keys, which acts on this list even if the other one had been in use.
    /// </summary>
    private void SendFromThisList<TMessage>(TMessage message)
        where TMessage : class
    {
        if (GetClipListViewModel() is { } list)
            _clipLists?.Use(list);

        _messenger.Send(message);
    }

    /// <summary>
    /// Clicking in a list makes it the one in use. The clip clicked goes on the clipboard even if it was already this
    /// list's selected one, as in ClipMate 7.
    /// </summary>
    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (GetClipListViewModel() is not { } list || _clipLists?.Use(list) != true)
            return;

        if (e.OriginalSource is DependencyObject source && FindRowAt(source) != null)
            list.PickAgain();

        // A right click doesn't bring the keyboard here, and closing its menu would give it back to the other list
        if (!IsKeyboardFocusWithin)
            FocusList();
    }

    private void OnGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (GetClipListViewModel() is not { } list || _clipLists == null || _clipLists.Current == list)
            return;

        // Only the Tab key brings the user here on purpose: the mouse was handled before. Otherwise a menu closed or the
        // window became active, and the keyboard went back to where it had been
        if (e.OldFocus == null || !Keyboard.IsKeyDown(Key.Tab))
            FocusReturned?.Invoke(this, EventArgs.Empty);
        else if (_clipLists.Use(list))
            list.PickAgain();
    }

    private void OnPreviewDragOver(object sender, DragEventArgs e)
    {
        if (GetOtherListsClips(e) is not { } clips)
            return;

        e.Effects = GetDropEffect(clips, e.AllowedEffects);
        e.Handled = true;
    }

    private void OnPreviewDrop(object sender, DragEventArgs e)
    {
        if (GetOtherListsClips(e) is not { } clips)
            return;

        e.Handled = true;
        e.Effects = GetDropEffect(clips, e.AllowedEffects);
        if (e.Effects != DragDropEffects.None)
            ClipDrop.Drop(clips, GetCollectionNode(), _messenger, this);
    }

    /// <summary>
    /// Clips dragged over this list from another one, or null.
    /// </summary>
    private ClipDragData? GetOtherListsClips(DragEventArgs e) =>
        e.Data.GetData(typeof(ClipDragData)) is ClipDragData clips && !ReferenceEquals(clips, _dragClips)
            ? clips
            : null;

    private DragDropEffects GetDropEffect(ClipDragData clips, DragDropEffects allowedEffects)
    {
        var node = GetCollectionNode();
        if (GetClipListViewModel() is not { IsReadOnly: false } list || GetTree()?.IsReadOnlyDatabase(node) != false)
            return DragDropEffects.None;

        // Both lists can show the same collection
        return list.ShowsAll(clips.DatabaseKey, clips.ClipIds)
            ? DragDropEffects.None
            : ClipDrop.GetEffect(clips, node, allowedEffects);
    }

    /// <summary>
    /// The tree's node of the collection this list shows, or null for search results, the Trash and Remote Databases.
    /// </summary>
    private TreeNodeBase? GetCollectionNode() => GetClipListViewModel() switch
    {
        TackedClipListViewModel tacked => tacked.Node,
        { CurrentFolderId: null, CurrentCollectionId: { } collectionId } when GetTree()?.SelectedNode is { } node &&
                                                                              CollectionTreeNavigator.GetCollection(node)?.Id == collectionId => node,
        var _ => null,
    };

    private static CollectionTreeViewModel? GetTree() => ((App)Application.Current).ServiceProvider.GetService<CollectionTreeViewModel>();
}
