using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using ClipMate.App.Helpers;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using CommunityToolkit.Mvvm.Messaging;
using DevExpress.Xpf.Grid;
using Binding = System.Windows.Data.Binding;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using ModifierKeys = System.Windows.Input.ModifierKeys;

namespace ClipMate.App.Controls;

/// <summary>
/// QuickPick: "?" and part of a title lists the matching clips of the list above it, in the grid shortcut mode uses.
/// </summary>
public partial class ClipListControl
{
    private readonly QuickPickFilter _quickPick = new();
    private readonly ObservableCollection<Clip> _quickPickClips = [];

    // Selecting a clip in one grid selects it in the other too, which must not be taken for a pick there
    private bool _isSyncingQuickPickSelection;

    /// <summary>
    /// Takes the characters typed in the list. Unlike keys, they are right for every keyboard layout.
    /// </summary>
    private void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (!_isInShortcutMode)
            e.Handled = TypeQuickPick(e.Text);
    }

    private bool TypeQuickPick(string text)
    {
        var wasActive = _quickPick.IsActive;
        if (!_quickPick.Type(text))
            return false;

        if (!wasActive)
            BeginQuickPick();

        FilterQuickPick();
        return true;
    }

    /// <summary>
    /// Handles the keys that aren't text while QuickPick is on.
    /// </summary>
    private void HandleQuickPickKey(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                EndQuickPick();
                break;
            case Key.Back:
                e.Handled = true;
                _quickPick.Backspace();
                if (_quickPick.IsActive)
                    FilterQuickPick();
                else
                    EndQuickPick();

                break;
            // The grid would use the key itself, so it would never arrive as text
            case Key.Space when Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift:
                e.Handled = TypeQuickPick(" ");
                break;
        }
    }

    private void BeginQuickPick()
    {
        ShortcutTitleColumn.Header = "Title";
        ShortcutsDataGrid.ItemsSource = _quickPickClips;
        ShortcutsPanel.Visibility = Visibility.Visible;
        ClipTableView.ShowColumnHeaders = false;
    }

    private void EndQuickPick()
    {
        if (!_quickPick.IsActive && !ReferenceEquals(ShortcutsDataGrid.ItemsSource, _quickPickClips))
            return;

        _quickPick.End();
        _messenger.Send(new ShortcutModeStatusMessage(false, string.Empty, 0));

        var hadFocus = ShortcutsDataGrid.IsKeyboardFocusWithin;
        _isSyncingQuickPickSelection = true;
        try
        {
            _quickPickClips.Clear();
            ShortcutTitleColumn.Header = "Shortcut - Title";
            BindingOperations.SetBinding(ShortcutsDataGrid, DataControlBase.ItemsSourceProperty,
                new Binding(nameof(ShortcutClips)) { Source = this });
            ShortcutsPanel.Visibility = Visibility.Collapsed;
            ClipTableView.ShowColumnHeaders = true;
        }
        finally
        {
            _isSyncingQuickPickSelection = false;
        }

        if (hadFocus)
            ClipDataGrid.Focus();
    }

    /// <summary>
    /// Lists the clips that match what has been typed and selects the first one, as ClipMate 7 does.
    /// </summary>
    private void FilterQuickPick()
    {
        var matches = GetDisplayedClips().Where(_quickPick.Matches).ToList();

        _isSyncingQuickPickSelection = true;
        try
        {
            _quickPickClips.Clear();
            foreach (var item in matches)
                _quickPickClips.Add(item);

            // The current row alone isn't shown as selected
            ShortcutsDataGrid.UnselectAll();
            ShortcutsDataGrid.CurrentItem = matches.FirstOrDefault();
            if (matches.Count > 0)
                ShortcutsDataGrid.SelectItem(ShortcutsDataGrid.FindRow(matches[0]));
        }
        finally
        {
            _isSyncingQuickPickSelection = false;
        }

        SendQuickPickStatus();

        if (matches.Count == 0)
            return;

        SelectQuickPickClip(matches[0]);

        // The arrow keys then move through the matches, which needs the focus on the grid's view rather than the grid. The
        // panel just shown has no size to take focus with yet
        ShortcutsDataGrid.UpdateLayout();
        ShortcutsDataGrid.View.Focus();
    }

    private void SendQuickPickStatus() =>
        _messenger.Send(new ShortcutModeStatusMessage(true, _quickPick.Text, _quickPickClips.Count, _quickPick.CharactersNeeded));

    /// <summary>
    /// Selects a match in both grids, so the clip stays selected when QuickPick ends.
    /// </summary>
    private void SelectQuickPickClip(Clip clip)
    {
        _isSyncingQuickPickSelection = true;
        _isSyncingSelectionFromGrid = true;
        try
        {
            SyncGridFocusedRow(clip);
            SelectedItem = clip;
        }
        finally
        {
            _isSyncingSelectionFromGrid = false;
            _isSyncingQuickPickSelection = false;
        }

        UpdateQuickPickSelectedItems();
        RaiseEvent(new RoutedEventArgs(SelectionChangedEvent, this));
    }

    private void ShortcutsDataGrid_SelectionChanged(object sender, GridSelectionChangedEventArgs e)
    {
        if (_quickPick.IsActive && !_isSyncingQuickPickSelection)
            UpdateQuickPickSelectedItems();
    }

    private void UpdateQuickPickSelectedItems()
    {
        if (SelectedItems == null)
            return;

        var selected = ShortcutsDataGrid.SelectedItems.OfType<Clip>().ToList();
        if (selected.Count == 0 && ShortcutsDataGrid.CurrentItem is Clip current)
            selected.Add(current);

        if (selected.Count == 0 || selected.SequenceEqual(SelectedItems))
            return;

        SelectedItems.Clear();
        foreach (var item in selected)
            SelectedItems.Add(item);
    }

    /// <summary>
    /// Keeps the matches right while the list changes. A clip captured meanwhile is left out of them, as in ClipMate 7,
    /// and showing another list ends QuickPick.
    /// </summary>
    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_quickPick.IsActive)
            return;

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Reset when Items.Count == 0:
                EndQuickPick();
                break;
            case NotifyCollectionChangedAction.Reset:
                // Another page of the list was loaded
                var listed = _quickPickClips.ToHashSet();
                foreach (var item in Items.Where(p => !listed.Contains(p) && _quickPick.Matches(p)))
                    _quickPickClips.Add(item);

                SendQuickPickStatus();
                break;
            case NotifyCollectionChangedAction.Remove when e.OldItems != null:
                foreach (var item in e.OldItems.OfType<Clip>())
                    _quickPickClips.Remove(item);

                SendQuickPickStatus();
                break;
        }
    }

    /// <summary>
    /// The clips as the list shows them, which a column's sorting can put in another order than <see cref="Items" />.
    /// </summary>
    private List<Clip> GetDisplayedClips() => Enumerable.Range(0, ClipDataGrid.VisibleRowCount)
        .Select(p => ClipDataGrid.GetRow(ClipDataGrid.GetRowHandleByVisibleIndex(p)))
        .OfType<Clip>()
        .ToList();
}
