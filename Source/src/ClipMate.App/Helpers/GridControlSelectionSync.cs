using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Threading;
using DevExpress.Xpf.Grid;

namespace ClipMate.App.Helpers;

/// <summary>
/// Attached property helper to sync GridControl SelectedItems with a ViewModel collection.
/// Enables proper two-way synchronization across multiple views.
/// </summary>
public static class GridControlSelectionSync
{
    public static readonly DependencyProperty SelectedItemsProperty =
        DependencyProperty.RegisterAttached(
            "SelectedItems",
            typeof(IList),
            typeof(GridControlSelectionSync),
            new PropertyMetadata(null, OnSelectedItemsChanged));

    public static IList? GetSelectedItems(DependencyObject obj) => (IList?)obj.GetValue(SelectedItemsProperty);

    public static void SetSelectedItems(DependencyObject obj, IList? value) => obj.SetValue(SelectedItemsProperty, value);

    // The grid keeps its own subscription alive. The collection, which outlives the window, only refers to it weakly.
    private static readonly DependencyProperty _subscriptionProperty =
        DependencyProperty.RegisterAttached("Subscription", typeof(Subscription), typeof(GridControlSelectionSync));

    private static void OnSelectedItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not GridControl grid)
            return;

        (grid.GetValue(_subscriptionProperty) as Subscription)?.Stop();
        grid.SetValue(_subscriptionProperty, e.NewValue is IList and INotifyCollectionChanged
            ? new Subscription(grid, (IList)e.NewValue)
            : null);
    }

    private sealed class Subscription
    {
        private readonly GridControl _grid;
        private readonly IList _items;
        private bool _isUpdating;

        public Subscription(GridControl grid, IList items)
        {
            _grid = grid;
            _items = items;
            CollectionChangedEventManager.AddHandler((INotifyCollectionChanged)items, OnItemsChanged);
            grid.SelectionChanged += OnGridSelectionChanged;

            SyncToGrid();
        }

        public void Stop()
        {
            CollectionChangedEventManager.RemoveHandler((INotifyCollectionChanged)_items, OnItemsChanged);
            _grid.SelectionChanged -= OnGridSelectionChanged;
        }

        private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => QueueUpdate(SyncToGrid);

        private void OnGridSelectionChanged(object? sender, GridSelectionChangedEventArgs e) => QueueUpdate(() =>
        {
            _items.Clear();
            foreach (var item in _grid.SelectedItems)
                _items.Add(item);
        });

        private void QueueUpdate(Action update)
        {
            if (_isUpdating)
                return;

            _grid.Dispatcher.BeginInvoke(() =>
            {
                // The grid has moved on to another collection
                if (_grid.GetValue(_subscriptionProperty) != this)
                    return;

                _isUpdating = true;
                try
                {
                    update();
                }
                finally
                {
                    _isUpdating = false;
                }
            }, DispatcherPriority.DataBind);
        }

        private void SyncToGrid()
        {
            _grid.SelectedItems.Clear();
            foreach (var item in _items)
                _grid.SelectedItems.Add(item);
        }
    }
}
