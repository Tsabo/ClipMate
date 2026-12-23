using System.Windows;
using ClipMate.Core.Events;
using CommunityToolkit.Mvvm.Messaging;
using DevExpress.Xpf.Core;
using ClipModel = ClipMate.Core.Models.Clip;
using DragDropEffects = System.Windows.DragDropEffects;

namespace ClipMate.App.Controls;

/// <summary>
/// Dragging clips up and down the list to put them in the user's own order.
/// </summary>
public partial class ClipListControl
{
    private void TableView_DragRecordOver(object sender, DragRecordOverEventArgs e)
    {
        e.Effects = GetDroppedClips(e) == null || e.TargetRecord is not ClipModel
            ? DragDropEffects.None
            : DragDropEffects.Move;

        e.Handled = true;
    }

    private void TableView_DropRecord(object sender, DropRecordEventArgs e)
    {
        // The grid would move the rows itself, which changes no sort key
        e.Handled = true;
        if (GetDroppedClips(e) is { } clips && e.TargetRecord is ClipModel target)
            _messenger.Send(new MoveClipsInListRequestedEvent(clips.Select(p => p.Id).ToList(), target.Id, e.DropPosition == DropPosition.After));
    }

    /// <summary>
    /// Keeps the grid from removing the clips dragged out of it; what a drop does to them is up to where they land.
    /// </summary>
    private void TableView_CompleteRecordDragDrop(object sender, CompleteRecordDragDropEventArgs e) => e.Handled = true;

    /// <summary>
    /// The clips of this list being dragged over it, or null for anything else, such as a collection or another list's clips.
    /// </summary>
    private static ClipModel[]? GetDroppedClips(DragEventArgsBase e) => e.IsFromOutside
        ? null
        : e.Data.GetData(typeof(ClipModel[])) as ClipModel[];
}
