using System.Windows.Input;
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
using DragDropEffects = System.Windows.DragDropEffects;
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

        // Clips dragged out of a Remote Database: Copy to local onto a local collection, never a move
        if (e.Data.GetDataPresent(typeof(RemoteClipDragData)))
        {
            e.Effects = GetCopyToLocalTarget(targetTreeNode) != null
                ? DragDropEffects.Copy
                : DragDropEffects.None;

            e.Handled = true;
            return;
        }

        // Check if we're dragging clips (from ClipListView)
        if (e.Data.GetDataPresent(typeof(Clip[])))
        {
            // Allow dropping clips only onto CollectionTreeNode (not virtual containers, not folders)
            if (targetTreeNode is CollectionTreeNode collectionNode)
            {
                // Don't allow dropping into read-only or virtual collections
                if (collectionNode.Collection.ReadOnly || collectionNode.Collection.IsVirtual)
                    e.Effects = DragDropEffects.None;
                else
                    e.Effects = DragDropEffects.Move;
            }
            else
                e.Effects = DragDropEffects.None;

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
        // Dropping Remote Database clips on a local collection is Copy to local
        if (e.Data.GetData(typeof(RemoteClipDragData)) is RemoteClipDragData remoteClips)
        {
            var target = GetCopyToLocalTarget(TreeView.GetNodeByRowHandle(e.TargetRowHandle)?.Content as TreeNodeBase);
            if (target is var (databaseKey, collectionId) && remoteClips.ClipIds.Count > 0)
            {
                _messenger.Send(new CopyToLocalRequestedEvent(remoteClips.ClipIds, remoteClips.SourceDatabaseKey,
                    databaseKey, collectionId));
            }

            e.Handled = true;
            return;
        }

        if (DataContext is not CollectionTreeViewModel viewModel)
            return;

        // Check if we're dropping clips (from ClipListView)
        if (e.Data.GetDataPresent(typeof(Clip[])))
        {
            if (e.Data.GetData(typeof(Clip[])) is not Clip[] clips || clips.Length == 0)
            {
                e.Handled = true;
                return;
            }

            // Get target collection node
            var clipTargetNode = TreeView.GetNodeByRowHandle(e.TargetRowHandle);
            if (clipTargetNode?.Content is not CollectionTreeNode clipTargetCollection)
            {
                e.Handled = true;
                return;
            }

            try
            {
                // Call ViewModel method to move clips to the target collection
                await viewModel.MoveClipsToCollectionAsync(
                    clips.Select(p => p.Id).ToList(),
                    clipTargetCollection.Collection.Id,
                    null); // DatabaseId will be determined by the ViewModel
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Move clips failed");
            }

            e.Handled = true;
            return;
        }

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
    /// The local Database and collection that Copy to local copies into when remote clips are dropped on
    /// <paramref name="node" />: a local, writable, non-virtual collection. <c>null</c> for anything else, including
    /// every node of a Remote Database.
    /// </summary>
    private static (string DatabaseKey, Guid CollectionId)? GetCopyToLocalTarget(TreeNodeBase? node)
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
