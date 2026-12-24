using System.ComponentModel;
using System.Windows;
using ClipMate.Core.Models;
using DevExpress.Xpf.Grid;
using ClipModel = ClipMate.Core.Models.Clip;

namespace ClipMate.App.Controls;

/// <summary>
/// Shows how the collection is sorted, and says when the user sorts it by clicking a column's heading.
/// </summary>
public partial class ClipListControl
{
    private static readonly Dictionary<ClipListColumn, string> _sortFields = new()
    {
        [ClipListColumn.Title] = nameof(ClipModel.DisplayTitle),
        [ClipListColumn.SortKey] = nameof(ClipModel.SortKey),
        [ClipListColumn.CapturedAt] = nameof(ClipModel.CapturedAt),
        [ClipListColumn.Size] = nameof(ClipModel.Size),
        [ClipListColumn.Source] = nameof(ClipModel.SourceDisplay),
        [ClipListColumn.User] = nameof(ClipModel.UserDisplay),
        [ClipListColumn.SourceUrl] = nameof(ClipModel.SourceUrl),
    };

    /// <summary>
    /// Dependency property for how the list is sorted, or null for the order the clips came in
    /// </summary>
    public static readonly DependencyProperty SortProperty =
        DependencyProperty.Register(
            nameof(Sort),
            typeof(ClipListSort),
            typeof(ClipListControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSortChanged));

    // The grid reports sorting set by the program like sorting picked by the user
    private bool _isSyncingSort;

    /// <summary>
    /// Gets or sets how the list is sorted, or null for the order the clips came in
    /// </summary>
    public ClipListSort? Sort
    {
        get => (ClipListSort?)GetValue(SortProperty);
        set => SetValue(SortProperty, value);
    }

    private static void OnSortChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ClipListControl { _isSyncingSort: false } control)
            control.ShowSort((ClipListSort?)e.NewValue);
    }

    private void ShowSort(ClipListSort? sort)
    {
        _isSyncingSort = true;
        try
        {
            if (sort == null || !_sortFields.TryGetValue(sort.Column, out var field))
            {
                ClipDataGrid.ClearSorting();
                return;
            }

            ClipDataGrid.SortInfo.ClearAndAddRange(new GridSortInfo(field, sort.Ascending
                ? ListSortDirection.Ascending
                : ListSortDirection.Descending));
        }
        finally
        {
            _isSyncingSort = false;
        }
    }

    private void ClipDataGrid_EndSorting(object sender, RoutedEventArgs e)
    {
        if (_isSyncingSort)
            return;

        var info = ClipDataGrid.SortInfo.FirstOrDefault();
        var sort = _sortFields
            .Where(p => p.Value == info?.FieldName)
            .Select(p => new ClipListSort(p.Key, info?.SortOrder == ListSortDirection.Ascending))
            .FirstOrDefault();

        // Also raised when the clips change
        if (sort == Sort)
            return;

        _isSyncingSort = true;
        try
        {
            Sort = sort;
        }
        finally
        {
            _isSyncingSort = false;
        }
    }
}
