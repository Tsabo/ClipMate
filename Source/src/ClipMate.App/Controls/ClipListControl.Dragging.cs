using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using ClipMate.App.Helpers;
using ClipMate.App.Models;
using ClipMate.App.ViewModels;
using ClipMate.Core.Events;
using CommunityToolkit.Mvvm.Messaging;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Grid;
using Microsoft.Extensions.Logging;
using ClipModel = ClipMate.Core.Models.Clip;
using DataObject = System.Windows.DataObject;
using DragDrop = System.Windows.DragDrop;
using DragDropEffects = System.Windows.DragDropEffects;
using IDataObject = System.Windows.IDataObject;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace ClipMate.App.Controls;

/// <summary>
/// Dragging clips: up and down the list to put them in the user's own order, to collections, and into other programs.
/// </summary>
public partial class ClipListControl
{
    /// <summary>
    /// How long starting a drag may wait for the clips' content. After that, only ClipMate's own windows take them.
    /// </summary>
    private static readonly TimeSpan _dragContentTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Raised when clips dragged from this list have been dropped, or the drag was canceled.
    /// </summary>
    public event EventHandler? DragEnded;

    /// <summary>
    /// Gets whether clips are being dragged from this list.
    /// </summary>
    public bool IsDragging { get; private set; }

    // The clips being dragged with the left button, so that dropping them on this list arranges them
    private ClipDragData? _leftDragClips;

    // The clips being dragged with either button, to tell them from another list's
    private ClipDragData? _dragClips;

    // Set once a drag with the left button ends, until the button goes down again: it is still down after Escape
    private bool _isLeftDragOver;

    // Where the right button went down on a clip, until it is released or the drag starts
    private Point? _rightDragStart;
    private ClipModel? _rightDragClip;

    private void TableView_StartRecordDrag(object sender, StartRecordDragEventArgs e)
    {
        // The grid only says when. Its own drag has no answer to a program that fails to take the clips.
        e.Handled = true;
        e.AllowDrag = false;
        if (_isLeftDragOver)
            return;

        try
        {
            DragClips(e.Records.OfType<ClipModel>().ToList(), false);
        }
        finally
        {
            _leftDragClips = null;
            _isLeftDragOver = true;
        }
    }

    private void ClipDataGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => _isLeftDragOver = false;

    private void ClipDataGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        _rightDragStart = null;
        if (e.OriginalSource is not DependencyObject source || FindRowAt(source) is not { } row)
            return;

        _rightDragClip = ClipDataGrid.GetRow(row) as ClipModel;
        _rightDragStart = e.GetPosition(ClipDataGrid);
    }

    private void ClipDataGrid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_rightDragStart is not { } start || _rightDragClip is not { } clip)
            return;

        if (e.RightButton != MouseButtonState.Pressed)
        {
            _rightDragStart = null;
            return;
        }

        var distance = e.GetPosition(ClipDataGrid) - start;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _rightDragStart = null;
        e.Handled = true;

        // The grid only drags with the left button
        DragClips(SelectedItems?.Contains(clip) == true
            ? SelectedItems.ToList()
            : [clip], true);
    }

    /// <summary>
    /// Drags <paramref name="clips" /> until they are dropped or the drag is canceled.
    /// </summary>
    private void DragClips(IReadOnlyCollection<ClipModel> clips, bool asksForAction)
    {
        var data = new DataObject();
        try
        {
            if (AddDragData(data, clips, asksForAction) is not { } allowedEffects)
                return;

            IsDragging = true;
            DragDrop.DoDragDrop(ClipDataGrid, data, allowedEffects);
        }
        catch (COMException ex)
        {
            // Its failure to take a drop comes back here, for example when it accepts clips that offer it nothing
            _logger.LogWarning(ex, "The program that clips were dragged into could not take them");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to drag clips");
        }
        finally
        {
            _dragClips = null;
            if (IsDragging)
            {
                IsDragging = false;
                DragEnded?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>
    /// Offers <paramref name="clips" /> to ClipMate's windows and their content to other programs. A locked clip has no
    /// content to offer.
    /// </summary>
    /// <returns>What may be done with them, or null when they can't be dragged.</returns>
    private DragDropEffects? AddDragData(IDataObject data, IReadOnlyCollection<ClipModel> clips, bool asksForAction)
    {
        if (GetClipListViewModel() is not { CurrentDatabaseKey: { } databaseKey } viewModel || clips.Count == 0)
            return null;

        // A selection comes in the order it was made
        var clipIds = clips.Select(p => p.Id).ToHashSet();
        var orderedIds = GetDisplayedClips().Where(p => clipIds.Contains(p.Id)).Select(p => p.Id).ToList();
        var dragged = new ClipDragData(databaseKey, orderedIds, !viewModel.IsReadOnly, asksForAction);
        data.SetData(typeof(ClipDragData), dragged);
        _dragClips = dragged;
        if (!asksForAction)
            _leftDragClips = dragged;

        AddContentForOtherPrograms(data, viewModel, databaseKey, orderedIds);

        return ClipDragFormats.HasFiles(data)
            ? DragDropEffects.Copy | DragDropEffects.Link
            : DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
    }

    private void AddContentForOtherPrograms(IDataObject data, ClipListViewModel viewModel, string databaseKey, IReadOnlyList<Guid> clipIds)
    {
        if (_currentClipWriter is not { } writer)
            return;

        try
        {
            // The drag has to offer everything it has when it starts, so this waits. It loads on another thread, which
            // never needs this one.
            using var timeout = new CancellationTokenSource(_dragContentTimeout);
            var token = timeout.Token;
            var loading = Task.Run(() => writer.LoadForDragAsync(databaseKey, clipIds, token), token);
            if (loading.Wait(_dragContentTimeout) && loading.Result is { } content)
                ClipDragFormats.AddTo(data, writer.GetFormatsToDrag(content));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load the dragged clips for other programs (Remote Database: {IsRemote})", viewModel.IsRemoteDatabase);
        }
    }

    private void TableView_DragRecordOver(object sender, DragRecordOverEventArgs e)
    {
        e.Effects = GetClipsToArrange(e) == null || e.TargetRecord is not ClipModel
            ? DragDropEffects.None
            : e.AllowedEffects.HasFlag(DragDropEffects.Move)
                ? DragDropEffects.Move
                : DragDropEffects.Copy;

        e.Handled = true;
    }

    private void TableView_DropRecord(object sender, DropRecordEventArgs e)
    {
        // The grid would move the rows itself, which changes no sort key
        e.Handled = true;
        if (GetClipsToArrange(e) is { } clipIds && e.TargetRecord is ClipModel target)
            _messenger.Send(new MoveClipsInListRequestedEvent(clipIds, target.Id, e.DropPosition == DropPosition.After));
    }

    /// <summary>
    /// Keeps the grid from removing the clips dragged out of it; what a drop does to them is up to where they land.
    /// </summary>
    private void TableView_CompleteRecordDragDrop(object sender, CompleteRecordDragDropEventArgs e) => e.Handled = true;

    /// <summary>
    /// The clips of this list being dragged over it, or null for anything else: a collection, another list's clips, or
    /// clips that can't be moved.
    /// </summary>
    private IReadOnlyList<Guid>? GetClipsToArrange(DragEventArgsBase e) =>
        e.Data.GetData(typeof(ClipDragData)) is ClipDragData { CanMove: true, AsksForAction: false } clips && ReferenceEquals(clips, _leftDragClips)
            ? clips.ClipIds
            : null;
}
