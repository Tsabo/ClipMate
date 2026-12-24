using System.Windows.Input;
using DevExpress.Xpf.Grid;

namespace ClipMate.App.Controls;

/// <summary>
/// Shows the clips as rows or as thumbnails. Both are views of the same grid, so the clips, their order and what is
/// selected are the same in each.
/// </summary>
public partial class ClipListControl
{
    /// <summary>
    /// Dependency property for whether the clips are shown as thumbnails
    /// </summary>
    public static readonly DependencyProperty ShowsThumbnailsProperty =
        DependencyProperty.Register(
            nameof(ShowsThumbnails),
            typeof(bool),
            typeof(ClipListControl),
            new PropertyMetadata(false, (d, _) => ((ClipListControl)d).ShowView()));

    /// <summary>
    /// Dependency property for the key of the database the thumbnails are read from
    /// </summary>
    public static readonly DependencyProperty ThumbnailDatabaseKeyProperty =
        DependencyProperty.Register(
            nameof(ThumbnailDatabaseKey),
            typeof(string),
            typeof(ClipListControl),
            new PropertyMetadata(null));

    private bool _isSwitchingView;
    private CardView? _thumbnailView;

    /// <summary>
    /// Gets or sets whether the clips are shown as thumbnails instead of rows
    /// </summary>
    public bool ShowsThumbnails
    {
        get => (bool)GetValue(ShowsThumbnailsProperty);
        set => SetValue(ShowsThumbnailsProperty, value);
    }

    /// <summary>
    /// Gets or sets the key of the database the thumbnails are read from
    /// </summary>
    public string? ThumbnailDatabaseKey
    {
        get => (string?)GetValue(ThumbnailDatabaseKeyProperty);
        set => SetValue(ThumbnailDatabaseKeyProperty, value);
    }

    private void ShowView()
    {
        var hadFocus = ClipDataGrid.IsKeyboardFocusWithin;
        var selected = SelectedItems?.ToList() ?? [];
        var current = SelectedItem;

        if (ShowsThumbnails && _thumbnailView == null)
        {
            _thumbnailView = (CardView)FindResource("ThumbnailView");
            _thumbnailView.ShowColumnHeaders = ClipTableView.ShowColumnHeaders;
        }

        // A new view starts with nothing selected, which isn't the user's doing
        _isSwitchingView = true;
        try
        {
            ClipDataGrid.View = ShowsThumbnails
                ? _thumbnailView
                : ClipTableView;

            SyncGridFocusedRow(current);
            ClipDataGrid.SelectedItems.Clear();
            foreach (var item in selected)
                ClipDataGrid.SelectedItems.Add(item);
        }
        finally
        {
            _isSwitchingView = false;
        }

        if (hadFocus)
            Dispatcher.InvokeAsync(FocusList);
    }

    private void SetColumnHeaders(bool isShown)
    {
        ClipTableView.ShowColumnHeaders = isShown;
        if (_thumbnailView != null)
            _thumbnailView.ShowColumnHeaders = isShown;
    }

    /// <summary>
    /// The row of the clip at <paramref name="source" />, or null between clips and on headings and scroll bars.
    /// </summary>
    private int? FindRowAt(DependencyObject source)
    {
        GridViewHitInfoBase? hit = ClipDataGrid.View switch
        {
            TableView view => view.CalcHitInfo(source),
            CardView view => view.CalcHitInfo(source),
            var _ => null,
        };

        return hit is { InRow: true }
            ? hit.RowHandle
            : null;
    }

    private async void ThumbnailView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && _preferences.QuickPastePasteOnDoubleClick &&
            e.OriginalSource is DependencyObject source && FindRowAt(source) != null)
            await TriggerQuickPasteAsync();
    }
}
