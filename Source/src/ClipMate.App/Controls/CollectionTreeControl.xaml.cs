using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ClipMate.App.Models;
using ClipMate.App.Models.TreeNodes;
using ClipMate.App.ViewModels;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Networking;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.Messaging;
using DevExpress.Xpf.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Application = System.Windows.Application;
using ContextMenu = System.Windows.Controls.ContextMenu;
using DragDropEffects = System.Windows.DragDropEffects;
using MenuItem = System.Windows.Controls.MenuItem;
using ModifierKeys = System.Windows.Input.ModifierKeys;

namespace ClipMate.App.Controls;

/// <summary>
/// Interaction logic for CollectionTreeControl.xaml
/// Displays hierarchical collection tree using DevExpress TreeListControl.
/// Structure: Database -> Collections/Virtual Collections -> Folders
/// </summary>
public partial class CollectionTreeControl : IRecipient<ExpandAllNodesRequestedEvent>, IRecipient<CollapseAllNodesRequestedEvent>
{
    private readonly IConfigurationService _configurationService;
    private readonly IMessenger _messenger;
    private readonly ILogger<CollectionTreeControl> _logger;

    public CollectionTreeControl()
    {
        InitializeComponent();

        // Get services from DI container
        var app = (App)Application.Current;
        _configurationService = app.ServiceProvider.GetRequiredService<IConfigurationService>();
        _messenger = app.ServiceProvider.GetRequiredService<IMessenger>();
        _logger = app.ServiceProvider.GetRequiredService<ILogger<CollectionTreeControl>>();

        // The control is unloaded and loaded again when the Explorer layout changes
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_messenger.IsRegistered<ExpandAllNodesRequestedEvent>(this))
            return;

        _messenger.Register<ExpandAllNodesRequestedEvent>(this);
        _messenger.Register<CollapseAllNodesRequestedEvent>(this);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // Unregister from messenger when control is unloaded
        _messenger.Unregister<ExpandAllNodesRequestedEvent>(this);
        _messenger.Unregister<CollapseAllNodesRequestedEvent>(this);
    }

    /// <summary>
    /// Handles CollapseAllNodesRequestedEvent to collapse all nodes in the tree.
    /// </summary>
    public void Receive(CollapseAllNodesRequestedEvent message) => TreeView.CollapseAllNodes();

    /// <summary>
    /// Handles ExpandAllNodesRequestedEvent to expand all nodes in the tree.
    /// </summary>
    public void Receive(ExpandAllNodesRequestedEvent message) => TreeView.ExpandAllNodes();

    /// <summary>
    /// Handles drag-over events to control where collections and clips can be dropped.
    /// Prevents dropping collections into virtual collections container or folders.
    /// Allows dropping clips onto any collection (except read-only ones).
    /// </summary>
    private void TreeView_DragRecordOver(object sender, DragRecordOverEventArgs e)
    {
        // Get the target node
        var targetNode = TreeView.GetNodeByRowHandle(e.TargetRowHandle);
        if (targetNode?.Content is not TreeNodeBase targetTreeNode)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        // Nothing can be dropped into, or rearranged in, a read-only Database
        if (DataContext is CollectionTreeViewModel tree && tree.IsReadOnlyDatabase(targetTreeNode))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        // Clips dragged out of the clip list
        if (e.Data.GetData(typeof(ClipDragData)) is ClipDragData clips)
        {
            e.Effects = GetClipDropEffect(clips, targetTreeNode, e.AllowedEffects);
            e.Handled = true;
            return;
        }

        // Original collection reordering logic
        if (e.Data.GetData(typeof(RecordDragDropData)) is not RecordDragDropData dragData || dragData.Records.Length == 0)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        // Only allow dragging CollectionTreeNode objects
        var sourceNodes = dragData.Records.OfType<CollectionTreeNode>().ToList();
        if (sourceNodes.Count == 0 || sourceNodes.Count != dragData.Records.Length)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        // Check if Alt key is required for drag/drop
        var preferences = _configurationService.Configuration.Preferences;
        if (preferences.AltKeyRequiredForDragDrop)
        {
            var isAltPressed = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
            if (!isAltPressed)
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
                return;
            }
        }

        // Prevent dropping into VirtualCollectionsContainerNode or FolderTreeNode
        if (targetTreeNode is VirtualCollectionsContainerNode or FolderTreeNode)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        // Prevent dropping virtual collections
        if (sourceNodes.Any(p => p.Collection.IsVirtual))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        // Only allow drop positions before/after, not inside (we're reordering, not nesting)
        if (e.DropPosition == DropPosition.Inside && targetTreeNode is not DatabaseTreeNode)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        // Allow the drop
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }

    /// <summary>
    /// Handles drop events to either reorder collections or move clips to a collection.
    /// </summary>
    private async void TreeView_DropRecord(object sender, DropRecordEventArgs e)
    {
        // Clips dropped from the clip list
        if (e.Data.GetData(typeof(ClipDragData)) is ClipDragData clips)
        {
            DropClips(clips, TreeView.GetNodeByRowHandle(e.TargetRowHandle)?.Content as TreeNodeBase);
            e.Handled = true;
            return;
        }

        if (DataContext is not CollectionTreeViewModel viewModel)
            return;

        // Original collection reordering logic
        if (e.Data.GetData(typeof(RecordDragDropData)) is not RecordDragDropData dragData)
        {
            e.Handled = true;
            return;
        }

        var droppedNodes = dragData.Records.OfType<CollectionTreeNode>().ToList();
        if (droppedNodes.Count == 0)
        {
            e.Handled = true;
            return;
        }

        // Get target node for collection reordering
        var targetNode = TreeView.GetNodeByRowHandle(e.TargetRowHandle);
        if (targetNode?.Content is not CollectionTreeNode targetCollectionNode)
        {
            e.Handled = true;
            return;
        }

        try
        {
            // Call ViewModel method to handle the reordering
            await viewModel.ReorderCollectionsAsync(
                droppedNodes.Select(p => p.Collection.Id).ToList(),
                targetCollectionNode.Collection.Id,
                e.DropPosition == DropPosition.After);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Drop failed");
        }

        e.Handled = true;
    }

    /// <summary>
    /// What dropping <paramref name="clips" /> on <paramref name="node" /> does: moves them, or copies them when they
    /// can't be moved from a Remote Database or were dragged with the right button, which asks.
    /// </summary>
    internal static DragDropEffects GetClipDropEffect(ClipDragData clips, TreeNodeBase? node, DragDropEffects allowedEffects)
    {
        if (GetClipDropTarget(node) == null || !(clips.CanMove || clips.AsksForAction || IsRemote(clips)))
            return DragDropEffects.None;

        return clips.CanMove && allowedEffects.HasFlag(DragDropEffects.Move)
            ? DragDropEffects.Move
            : DragDropEffects.Copy;
    }

    private static bool IsRemote(ClipDragData clips) => RemoteDatabaseKey.IsRemote(clips.DatabaseKey);

    private void DropClips(ClipDragData clips, TreeNodeBase? node)
    {
        if (GetClipDropTarget(node) is not var (databaseKey, collectionId) || clips.ClipIds.Count == 0)
            return;

        if (!clips.AsksForAction)
        {
            DropClips(clips, databaseKey, collectionId, !clips.CanMove);
            return;
        }

        var copy = new MenuItem { Header = "_Copy Here" };
        copy.Click += (_, _) => DropClips(clips, databaseKey, collectionId, true);
        var move = new MenuItem { Header = "_Move Here", IsEnabled = clips.CanMove };
        move.Click += (_, _) => DropClips(clips, databaseKey, collectionId, false);
        var menu = new ContextMenu { PlacementTarget = TreeView, Placement = PlacementMode.MousePoint };
        menu.Items.Add(copy);
        menu.Items.Add(move);
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Cancel" });

        // Once the drag is over: until then, it has the mouse
        _ = Dispatcher.BeginInvoke(() => menu.IsOpen = true, DispatcherPriority.Input);
    }

    private void DropClips(ClipDragData clips, string databaseKey, Guid collectionId, bool isCopy)
    {
        // Copying a Remote Database's clips is Copy to local
        if (IsRemote(clips))
            _messenger.Send(new CopyToLocalRequestedEvent(clips.ClipIds, clips.DatabaseKey, databaseKey, collectionId));
        else
            _messenger.Send(new DropClipsOnCollectionRequestedEvent(clips.DatabaseKey, clips.ClipIds, databaseKey, collectionId, isCopy));
    }

    /// <summary>
    /// The local Database and collection that clips dropped on <paramref name="node" /> go to: a local, writable, non-virtual collection. <c>null</c> for anything else, including
    /// every node of a Remote Database.
    /// </summary>
    private static (string DatabaseKey, Guid CollectionId)? GetClipDropTarget(TreeNodeBase? node)
    {
        if (node is not CollectionTreeNode { Collection: { ReadOnly: false, IsVirtual: false } collection })
            return null;

        for (var current = node.Parent; current != null; current = current.Parent)
        {
            if (current is DatabaseTreeNode databaseNode)
            {
                // Only local Databases have DatabaseTreeNodes; a Remote Database's node is a RemoteDatabaseTreeNode
                return string.IsNullOrEmpty(databaseNode.DatabasePath)
                    ? null
                    : (databaseNode.DatabasePath, collection.Id);
            }
        }

        return null;
    }

    /// <summary>
    /// Prevents DevExpress from automatically modifying the ItemsSource collection.
    /// This stops it from trying to insert Clip objects into the TreeNodeBase collection.
    /// All data modifications are handled manually in TreeView_DropRecord.
    /// </summary>
    private void TreeView_CompleteRecordDragDrop(object sender, CompleteRecordDragDropEventArgs e) => e.Handled = true;
}
