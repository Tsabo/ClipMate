using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Windows.Data;
using System.Windows.Input;
using ClipMate.App.Helpers;
using ClipMate.App.Models;
using ClipMate.App.Services;
using ClipMate.App.ViewModels;
using ClipMate.App.Views.Dialogs;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Models.Networking;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data.Services;
using CommunityToolkit.Mvvm.Messaging;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Grid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Application = System.Windows.Application;
using Binding = System.Windows.Data.Binding;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MenuItem = System.Windows.Controls.MenuItem;
using MessageBox = System.Windows.MessageBox;
using ModifierKeys = System.Windows.Input.ModifierKeys;
using Shortcut = ClipMate.Core.Models.Shortcut;

namespace ClipMate.App.Controls;

/// <summary>
/// Reusable ClipList grid component that displays clipboard clips.
/// Supports dual ClipList scenarios where multiple instances can be shown simultaneously.
/// </summary>
public partial class ClipListControl
{
    /// <summary>
    /// Dependency property for the collection of clips to display
    /// </summary>
    public static readonly DependencyProperty ItemsProperty =
        DependencyProperty.Register(
            nameof(Items),
            typeof(ObservableCollection<Clip>),
            typeof(ClipListControl),
            new PropertyMetadata(null, OnItemsChanged));

    /// <summary>
    /// Dependency property for the currently selected clip
    /// </summary>
    public static readonly DependencyProperty SelectedItemProperty =
        DependencyProperty.Register(
            nameof(SelectedItem),
            typeof(Clip),
            typeof(ClipListControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedItemChanged));

    /// <summary>
    /// Dependency property for the header text displayed above the grid
    /// </summary>
    public static readonly DependencyProperty HeaderTextProperty =
        DependencyProperty.Register(
            nameof(HeaderText),
            typeof(string),
            typeof(ClipListControl),
            new PropertyMetadata("Clips"));

    /// <summary>
    /// Dependency property for the selected items collection
    /// </summary>
    public static readonly DependencyProperty SelectedItemsProperty =
        DependencyProperty.Register(
            nameof(SelectedItems),
            typeof(ObservableCollection<Clip>),
            typeof(ClipListControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedItemsChanged));

    /// <summary>
    /// Dependency property for the shortcut clips collection (displayed during shortcut mode)
    /// </summary>
    public static readonly DependencyProperty ShortcutClipsProperty =
        DependencyProperty.Register(
            nameof(ShortcutClips),
            typeof(ObservableCollection<ShortcutClipViewModel>),
            typeof(ClipListControl),
            new PropertyMetadata(null));

    /// <summary>
    /// Dependency property for the shortcut filter text (displayed during shortcut mode)
    /// </summary>
    public static readonly DependencyProperty ShortcutFilterTextProperty =
        DependencyProperty.Register(
            nameof(ShortcutFilterText),
            typeof(string),
            typeof(ClipListControl),
            new PropertyMetadata(string.Empty));

    /// <summary>
    /// Dependency property indicating if any selected clips can be encrypted
    /// </summary>
    public static readonly DependencyProperty CanEncryptSelectionProperty =
        DependencyProperty.Register(
            nameof(CanEncryptSelection),
            typeof(bool),
            typeof(ClipListControl),
            new PropertyMetadata(false));

    /// <summary>
    /// Dependency property indicating if any selected clips can be decrypted
    /// </summary>
    public static readonly DependencyProperty CanDecryptSelectionProperty =
        DependencyProperty.Register(
            nameof(CanDecryptSelection),
            typeof(bool),
            typeof(ClipListControl),
            new PropertyMetadata(false));

    /// <summary>
    /// Dependency property indicating if any selected clips can be locked
    /// </summary>
    public static readonly DependencyProperty CanLockSelectionProperty =
        DependencyProperty.Register(
            nameof(CanLockSelection),
            typeof(bool),
            typeof(ClipListControl),
            new PropertyMetadata(false));

    /// <summary>
    /// Dependency property for whether the main grid shows the Collection column (while search results are shown)
    /// </summary>
    public static readonly DependencyProperty ShowsCollectionColumnProperty =
        DependencyProperty.Register(
            nameof(ShowsCollectionColumn),
            typeof(bool),
            typeof(ClipListControl),
            new PropertyMetadata(false, OnShowsCollectionColumnChanged));

    /// <summary>
    /// Routed event for selection changes
    /// </summary>
    public static readonly RoutedEvent SelectionChangedEvent =
        EventManager.RegisterRoutedEvent(
            nameof(SelectionChanged),
            RoutingStrategy.Bubble,
            typeof(RoutedEventHandler),
            typeof(ClipListControl));

    private readonly IConfigurationService? _configurationService;
    private readonly ICurrentClipWriter? _currentClipWriter;
    private readonly ILogger<ClipListControl> _logger;
    private readonly IMessenger _messenger;
    private readonly PreferencesConfiguration _preferences;
    private readonly IPasteTargetTracker? _pasteTargetTracker;
    private readonly IQuickPasteService? _quickPasteService;
    private readonly ShortcutService? _shortcutService;
    private string? _currentDatabaseKey;

    // Shortcut mode state
    private bool _isInShortcutMode;

    // Guards against re-entrancy between ClipDataGrid_CurrentItemChanged (grid -> SelectedItem)
    // and OnSelectedItemChanged (SelectedItem -> grid), which would otherwise fire each other.
    private bool _isSyncingSelectionFromGrid;
    private string _shortcutFilter = string.Empty;

    public ClipListControl()
    {
        InitializeComponent();

        // Initialize ShortcutClips collection
        ShortcutClips = [];

        // Get services from DI container
        var app = (App)Application.Current;
        _messenger = app.ServiceProvider.GetService<IMessenger>()!;
        _shortcutService = app.ServiceProvider.GetService<ShortcutService>();
        _quickPasteService = app.ServiceProvider.GetService<IQuickPasteService>();
        _pasteTargetTracker = app.ServiceProvider.GetService<IPasteTargetTracker>();
        _currentClipWriter = app.ServiceProvider.GetService<ICurrentClipWriter>();
        _configurationService = app.ServiceProvider.GetService<IConfigurationService>();
        _logger = app.ServiceProvider.GetService<ILogger<ClipListControl>>()!;
        var options = app.ServiceProvider.GetService<IOptions<ClipMateConfiguration>>();
        _preferences = options?.Value.Preferences ?? new PreferencesConfiguration();

        // Register for clip updated messages
        _messenger.Register<ClipUpdatedMessage>(this, OnClipUpdated);
        _messenger.Register<DisplayedClipsQuery>(this, OnDisplayedClipsQuery);

        // Attach keyboard event handlers to the UserControl itself to capture events
        // before DevExpress GridControl can handle them
        PreviewKeyDown += ClipDataGrid_PreviewKeyDown;
        PreviewMouseWheel += OnPreviewMouseWheel;
        PreviewTextInput += OnPreviewTextInput;

        Loaded += (_, _) => AppFonts.ApplyClipList(this);
    }

    /// <summary>
    /// Shows the clips in a font, or in the window's font when no font is given (the Fonts options tab).
    /// </summary>
    public void ApplyFont(string? family, double sizeInPoints)
    {
        AppFonts.SetFont(ClipDataGrid, family, sizeInPoints);
        AppFonts.SetFont(ShortcutsDataGrid, family, sizeInPoints);
    }

    /// <summary>
    /// Gets or sets the collection of clips to display
    /// </summary>
    public ObservableCollection<Clip> Items
    {
        get => (ObservableCollection<Clip>)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <summary>
    /// Gets or sets the collection of selected clips
    /// </summary>
    public ObservableCollection<Clip> SelectedItems
    {
        get => (ObservableCollection<Clip>)GetValue(SelectedItemsProperty);
        set => SetValue(SelectedItemsProperty, value);
    }

    /// <summary>
    /// Gets or sets the currently selected clip
    /// </summary>
    public Clip? SelectedItem
    {
        get => (Clip?)GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    /// <summary>
    /// Gets or sets the header text displayed above the grid
    /// </summary>
    public string HeaderText
    {
        get => (string)GetValue(HeaderTextProperty);
        set => SetValue(HeaderTextProperty, value);
    }

    /// <summary>
    /// Gets or sets the collection of shortcut clips (displayed during shortcut mode)
    /// </summary>
    public ObservableCollection<ShortcutClipViewModel> ShortcutClips
    {
        get => (ObservableCollection<ShortcutClipViewModel>)GetValue(ShortcutClipsProperty);
        set => SetValue(ShortcutClipsProperty, value);
    }

    /// <summary>
    /// Gets or sets the shortcut filter text (displayed during shortcut mode)
    /// </summary>
    public string ShortcutFilterText
    {
        get => (string)GetValue(ShortcutFilterTextProperty);
        set => SetValue(ShortcutFilterTextProperty, value);
    }

    /// <summary>
    /// Gets whether any selected clips can be encrypted (are not currently encrypted)
    /// </summary>
    public bool CanEncryptSelection
    {
        get => (bool)GetValue(CanEncryptSelectionProperty);
        private set => SetValue(CanEncryptSelectionProperty, value);
    }

    /// <summary>
    /// Gets whether any selected clips can be decrypted (are currently encrypted)
    /// </summary>
    public bool CanDecryptSelection
    {
        get => (bool)GetValue(CanDecryptSelectionProperty);
        private set => SetValue(CanDecryptSelectionProperty, value);
    }

    /// <summary>
    /// Gets whether any selected clips can be locked (are temporarily decrypted)
    /// </summary>
    public bool CanLockSelection
    {
        get => (bool)GetValue(CanLockSelectionProperty);
        private set => SetValue(CanLockSelectionProperty, value);
    }

    /// <summary>
    /// Gets or sets whether the main grid shows the Collection column, which names where each search result came from
    /// </summary>
    public bool ShowsCollectionColumn
    {
        get => (bool)GetValue(ShowsCollectionColumnProperty);
        set => SetValue(ShowsCollectionColumnProperty, value);
    }

    private static void OnShowsCollectionColumnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ClipListControl control)
            control.CollectionColumn.Visible = (bool)e.NewValue;
    }

    /// <summary>
    /// Handles external changes to SelectedItem (e.g. from hotkey-driven navigation in the ViewModel)
    /// by moving the grid's focused row to match and scrolling it into view. Without this, the grid's
    /// CurrentItemChanged event (grid -> SelectedItem) only flows one direction, so changes made to
    /// SelectedItem from outside the grid never move the visible highlighted/focused row.
    /// </summary>
    private static void OnSelectedItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ClipListControl control || control._isSyncingSelectionFromGrid)
            return;

        control.SyncGridFocusedRow(e.NewValue as Clip);
    }

    /// <summary>
    /// Selects the previous or next clip instead of scrolling, when the General options or a held Ctrl or Shift say so.
    /// </summary>
    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_isInShortcutMode || _quickPick.IsActive || _configurationService == null ||
            !ClipListWheel.SelectsClip(_configurationService.Configuration.Preferences.MousewheelSelectsClip, Keyboard.Modifiers))
            return;

        e.Handled = true;

        // The rows as shown, which a column's sorting can put in another order than the clips
        var row = ClipListWheel.NextRow(ClipDataGrid.GetRowVisibleIndexByHandle(ClipTableView.FocusedRowHandle), e.Delta, ClipDataGrid.VisibleRowCount);
        if (ClipDataGrid.GetRow(ClipDataGrid.GetRowHandleByVisibleIndex(row)) is not Clip clip || clip == SelectedItem)
        {
            _logger.LogDebug("Mouse wheel ignored: no clip further that way");
            return;
        }

        SelectedItem = clip;
        SelectedItems?.Clear();
        SelectedItems?.Add(clip);
    }

    private void OnDisplayedClipsQuery(object recipient, DisplayedClipsQuery query)
    {
        if (!IsVisible)
            return;

        query.Answer(GetDisplayedClips(), Window.GetWindow(this)?.IsActive == true);
    }

    private void SyncGridFocusedRow(Clip? clip)
    {
        if (ClipDataGrid == null || ClipTableView == null)
            return;

        if (clip == null)
        {
            ClipDataGrid.CurrentItem = null;
            return;
        }

        var rowHandle = ClipDataGrid.FindRow(clip);
        if (rowHandle == DataControlBase.InvalidRowHandle)
            return;

        ClipTableView.FocusedRowHandle = rowHandle;
        ClipTableView.ScrollIntoView(rowHandle);
    }

    private static void OnSelectedItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ClipListControl control)
            return;

        // Unsubscribe from old collection
        if (e.OldValue is ObservableCollection<Clip> oldCollection)
            oldCollection.CollectionChanged -= control.SelectedItems_CollectionChanged;


        if (e.NewValue is not ObservableCollection<Clip> newCollection)
            return;

        // Subscribe to new collection
        newCollection.CollectionChanged += control.SelectedItems_CollectionChanged;
        control.UpdateEncryptionMenuState();
    }

    private void SelectedItems_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateEncryptionMenuState();

    private void UpdateEncryptionMenuState()
    {
        if (SelectedItems.Count == 0)
        {
            CanEncryptSelection = false;
            CanDecryptSelection = false;
            CanLockSelection = false;
            return;
        }

        CanEncryptSelection = SelectedItems.Any(p => !p.Encrypted);
        CanDecryptSelection = SelectedItems.Any(p => p.Encrypted);
        CanLockSelection = SelectedItems.Any(p => p.IsDecrypted);
    }

    private static void OnItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ClipListControl control)
            return;

        if (e.OldValue is ObservableCollection<Clip> oldCollection)
            oldCollection.CollectionChanged -= control.OnItemsCollectionChanged;

        var newCollection = e.NewValue as ObservableCollection<Clip>;
        if (newCollection != null)
            newCollection.CollectionChanged += control.OnItemsCollectionChanged;

        control.EndQuickPick();
        control._logger.LogDebug("ClipListView.Items changed: Count={Count}", newCollection?.Count ?? 0);
    }

    /// <summary>
    /// Event raised when the selected clip changes
    /// </summary>
    public event RoutedEventHandler SelectionChanged
    {
        add => AddHandler(SelectionChangedEvent, value);
        remove => RemoveHandler(SelectionChangedEvent, value);
    }

    /// <summary>
    /// Handles the CurrentItemChanged event from the DevExpress GridControl
    /// </summary>
    private async void ClipDataGrid_CurrentItemChanged(object sender, CurrentItemChangedEventArgs e)
    {
        if (_isSyncingQuickPickSelection)
            return;

        // Determine which grid triggered the event
        var isShortcutGrid = Equals(sender, ShortcutsDataGrid);

        // A QuickPick match is a clip of this list, so it is selected like any other
        if (isShortcutGrid && _quickPick.IsActive)
        {
            if (e.NewItem is Clip match)
                SelectQuickPickClip(match);

            return;
        }

        // Update the SelectedItem property
        // Handle both Clip objects and ShortcutClipViewModel wrappers
        ShortcutClipViewModel? shortcutVm = null;
        var newClip = e.NewItem switch
        {
            Clip clip => clip,
            ShortcutClipViewModel vm => (shortcutVm = vm).Clip,
            var _ => null,
        };

        _logger.LogDebug("CurrentItemChanged - Grid: {Grid}, ClipId: {ClipId}",
            isShortcutGrid
                ? "Shortcuts"
                : "Clips", newClip?.Id);

        _isSyncingSelectionFromGrid = true;
        try
        {
            SelectedItem = newClip;
        }
        finally
        {
            _isSyncingSelectionFromGrid = false;
        }

        // Clear selection in the other grid
        if (isShortcutGrid)
        {
            // Shortcut grid was selected, clear main grid selection
            if (ClipDataGrid?.CurrentItem != null)
            {
                ClipDataGrid.CurrentItem = null;
                _logger.LogDebug("Cleared ClipDataGrid selection");
            }
        }
        else
        {
            // Main grid was selected, clear shortcut grid selection
            if (ShortcutsDataGrid?.CurrentItem != null)
            {
                ShortcutsDataGrid.CurrentItem = null;
                _logger.LogDebug("Cleared ShortcutsDataGrid selection");
            }
        }

        // Raise the SelectionChanged routed event
        RaiseEvent(new RoutedEventArgs(SelectionChangedEvent, this));

        // For shortcut selections, explicitly push to clipboard
        if (shortcutVm == null || newClip == null || _currentClipWriter == null)
            return;

        _logger.LogDebug("Pushing shortcut selection to clipboard: {ClipId}", newClip.Id);
        await _currentClipWriter.MakeCurrentAsync(shortcutVm.DatabaseKey, newClip.Id);
    }

    private async void ClipProperties_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedItem == null)
            return;

        var dialog = new ClipPropertiesDialog();
        var app = (App)Application.Current;
        if (app.ServiceProvider.GetService(typeof(ClipPropertiesViewModel)) is not ClipPropertiesViewModel viewModel)
            return;

        await viewModel.LoadClipAsync(SelectedItem);
        dialog.DataContext = viewModel;
        dialog.Owner = Application.Current.GetDialogOwner();
        dialog.ShowDialog();
    }

    private async void PasteNow_Click(object sender, RoutedEventArgs e) => await TriggerQuickPasteAsync();

    private void CreateNewClip_Click(object sender, RoutedEventArgs e) =>
        _messenger.Send(new CreateNewClipRequestedEvent(Guid.Empty));

    private void ViewClip_Click(object sender, RoutedEventArgs e)
    {
        var app = (App)Application.Current;
        if (app.ServiceProvider.GetService(typeof(IClipViewerWindowManager)) is IClipViewerWindowManager viewerManager)
            viewerManager.ToggleVisibility();
    }

    private async void QuickPasteTab_Click(object sender, RoutedEventArgs e)
    {
        if (_quickPasteService != null)
            await _quickPasteService.SendTabKeystroke();
    }

    private async void QuickPasteEnter_Click(object sender, RoutedEventArgs e)
    {
        if (_quickPasteService != null)
            await _quickPasteService.SendEnterKeystroke();
    }

    private void QuickPasteLockTarget_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem)
            _pasteTargetTracker?.SetLocked(menuItem.IsChecked);
    }

    private void QuickPasteGoBack_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem)
            _quickPasteService?.SetGoBackState(menuItem.IsChecked);
    }

    private void QuickPasteResetSequence_Click(object sender, RoutedEventArgs e)
    {
        var app = (App)Application.Current;
        if (app.ServiceProvider.GetService(typeof(ITemplateService)) is ITemplateService templateService)
            templateService.ResetSequenceCounter();
    }

    private void AppendClips_Click(object sender, RoutedEventArgs e) =>
        _messenger.Send(new AppendClipsRequestedEvent());

    private void UnDelete_Click(object sender, RoutedEventArgs e) =>
        _messenger.Send(new RestoreClipsRequestedEvent());

    private void ToggleMacro_Click(object sender, RoutedEventArgs e) =>
        _messenger.Send(new ToggleMacroRequestedEvent());

    private void SelectAnotherCollection_Click(object sender, RoutedEventArgs e) =>
        _messenger.Send(new SelectCollectionRequestedEvent());

    private void ConvertFilePointer_Click(object sender, RoutedEventArgs e) =>
        _messenger.Send(new ConvertFilePointerRequestedEvent());

    private void MoveToTop_Click(object sender, RoutedEventArgs e) =>
        _messenger.Send(new MoveClipSortOrderRequestedEvent(true));

    private void MoveToBottom_Click(object sender, RoutedEventArgs e) =>
        _messenger.Send(new MoveClipSortOrderRequestedEvent(false));

    private void ShowColumnHeaders_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem)
            ClipTableView.ShowColumnHeaders = menuItem.IsChecked;
    }

    private void ExportClips_Click(object sender, RoutedEventArgs e)
    {
        // Get database key from DataContext
        var databaseKey = DataContext switch
        {
            ClipListViewModel clipListVm => clipListVm.CurrentDatabaseKey,
            ExplorerWindowViewModel explorerVm => explorerVm.PrimaryClipList.CurrentDatabaseKey,
            var _ => _currentDatabaseKey,
        } ?? string.Empty;

        if (string.IsNullOrEmpty(databaseKey))
        {
            MessageBox.Show("Database key not available. Please select a collection first.",
                "Error", MessageBoxButton.OK, MessageBoxImage.Warning);

            return;
        }

        var app = (App)Application.Current;
        var exportVm = ActivatorUtilities.CreateInstance<FlatFileExportViewModel>(app.ServiceProvider);
        exportVm.Initialize(databaseKey, SelectedItems);
        var dialog = new FlatFileExportDialog(exportVm)
        {
            Owner = Application.Current.GetDialogOwner(),
        };

        dialog.ShowDialog();
    }

    private async void ChangeTitle_Click(object sender, RoutedEventArgs e) => await OpenRenameClipDialogAsync();

    private void DeleteItems_Click(object sender, RoutedEventArgs e)
    {
        // Send delete event with IDs of currently selected clips
        var clipIds = SelectedItems.Select(p => p.Id).ToList();
        _messenger.Send(new DeleteClipsRequestedEvent(clipIds));
    }

    private void OpenSourceUrl_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedItem?.SourceUrl == null)
            return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = SelectedItem.SourceUrl,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open URL: {ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Puts the clip's Source URL on the clipboard by itself, as ClipMate's own copy so it is not captured again
    /// (manual: ClipList, "Place Source URL On Clipboard").
    /// </summary>
    private async void PlaceSourceUrlOnClipboard_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedItem?.SourceUrl is not { Length: > 0 } sourceUrl || _currentClipWriter == null)
            return;

        try
        {
            await _currentClipWriter.PutOnClipboardAsync(new Clip
            {
                Id = Guid.NewGuid(),
                Type = ClipType.Text,
                Title = sourceUrl,
                TextContent = sourceUrl,
                CapturedAt = DateTimeOffset.Now,
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to place the source URL on the clipboard");
        }
    }

    /// <summary>
    /// Handles the start of a record drag operation to enable dragging clips to collection tree.
    /// Adds Clip objects to the drag data so they can be dropped on collections.
    /// </summary>
    private void TableView_StartRecordDrag(object sender, StartRecordDragEventArgs e)
    {
        // Clips of a Remote Database are never moved: dropping them on a local collection is Copy to local, so they
        // are offered only as RemoteClipDragData (never as Clip[], which collections treat as a move)
        var viewModel = GetClipListViewModel();
        if (viewModel?.IsRemoteDatabase == true)
        {
            var remoteClipIds = e.Records.OfType<Clip>().Select(p => p.Id).ToList();
            if (remoteClipIds.Count == 0 || viewModel.CurrentDatabaseKey == null)
            {
                e.Handled = true;
                e.AllowDrag = false;
                return;
            }

            e.Data.SetData(typeof(RemoteClipDragData), new RemoteClipDragData(viewModel.CurrentDatabaseKey, remoteClipIds));
            return;
        }

        // A read-only Database's clips can be copied, never moved, and dropping them on a collection is a move
        if (viewModel?.IsReadOnly == true)
        {
            _logger.LogDebug("Drag refused: the clips are in a read-only database");
            e.Handled = true;
            e.AllowDrag = false;
            return;
        }

        // Get the dragged clips
        var draggedClips = e.Records.OfType<Clip>().ToList();
        if (draggedClips.Count != 0)
        {
            // Add clips to drag data using a custom format
            e.Data.SetData(typeof(Clip[]), draggedClips.ToArray());
        }
    }

    /// <summary>
    /// Handles keyboard input for shortcut mode activation and filtering.
    /// </summary>
    private async void ClipDataGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Handle ENTER key for Universal QuickPaste
        if (e.Key == Key.Enter && !_isInShortcutMode && _preferences.QuickPastePasteOnEnter)
        {
            e.Handled = true;
            await TriggerQuickPasteAsync();
            return;
        }

        // Handle Ctrl+R for Rename Clip dialog
        if (e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            await OpenRenameClipDialogAsync();
            return;
        }

        if (_quickPick.IsActive)
        {
            HandleQuickPickKey(e);
            return;
        }

        // ESC exits shortcut mode
        if (e.Key == Key.Escape && _isInShortcutMode)
        {
            e.Handled = true;
            ExitShortcutMode();
            return;
        }

        // Backspace shortens the filter string
        if (e.Key == Key.Back && _isInShortcutMode && _shortcutFilter.Length > 0)
        {
            e.Handled = true;
            _shortcutFilter = _shortcutFilter[..^1];
            ShortcutFilterText = _shortcutFilter;

            // Exit shortcut mode if filter becomes empty (just the period)
            if (_shortcutFilter == ".")
            {
                ExitShortcutMode();
                return;
            }

            await FilterShortcutsAsync();
            return;
        }

        // Period (dot) key enters shortcut mode
        if (e.Key == Key.OemPeriod && !_isInShortcutMode)
        {
            e.Handled = true;
            await EnterShortcutModeAsync();
            return;
        }

        // In shortcut mode, capture alphanumeric and some special keys for filtering
        if (!_isInShortcutMode)
            return;

        var character = GetCharacterFromKey(e.Key, Keyboard.Modifiers);
        if (string.IsNullOrEmpty(character))
            return;

        e.Handled = true;
        _shortcutFilter += character;
        ShortcutFilterText = _shortcutFilter;
        await FilterShortcutsAsync();
    }

    /// <summary>
    /// Opens the Rename Clip dialog for the currently selected clip.
    /// </summary>
    private async Task OpenRenameClipDialogAsync()
    {
        if (SelectedItem == null)
            return;

        // Get database key from ViewModel
        // Note: When used in ExplorerWindow, DataContext is ExplorerWindowViewModel,
        // and we need to access PrimaryClipList.CurrentDatabaseKey through that
        var databaseKey = string.Empty;
        ClipListViewModel? clipListViewModel = null;

        if (DataContext is ClipListViewModel vm)
        {
            // Standalone usage - DataContext is ClipListViewModel
            clipListViewModel = vm;
            databaseKey = vm.CurrentDatabaseKey ?? string.Empty;
            _logger.LogDebug("Got database key from ClipListViewModel: '{DatabaseKey}'", databaseKey);
        }
        else if (DataContext is ExplorerWindowViewModel explorerVm)
        {
            // Used inside ExplorerWindow - get from PrimaryClipList
            clipListViewModel = explorerVm.PrimaryClipList;
            databaseKey = clipListViewModel.CurrentDatabaseKey ?? string.Empty;
            _logger.LogDebug("Got database key from ExplorerWindowViewModel.PrimaryClipList: '{DatabaseKey}'", databaseKey);
        }
        else
        {
            _logger.LogDebug("DataContext is neither ClipListViewModel nor ExplorerWindowViewModel, it's {DataContextType}",
                DataContext?.GetType().Name ?? "null");
        }

        // Fallback to _currentDatabaseKey if ViewModel doesn't have it
        if (string.IsNullOrEmpty(databaseKey))
        {
            databaseKey = _currentDatabaseKey ?? string.Empty;
            _logger.LogDebug("Fell back to _currentDatabaseKey: '{DatabaseKey}'", databaseKey);
        }

        // A read-only Database's clips cannot be renamed
        if (clipListViewModel?.IsReadOnly == true)
        {
            _messenger.Send(new StatusUpdateEvent(DatabaseMessages.ReadOnly, true));
            return;
        }

        if (string.IsNullOrEmpty(databaseKey))
        {
            _logger.LogError("No database key available. _currentDatabaseKey='{CurrentDatabaseKey}', ClipListViewModel.CurrentDatabaseKey='{ViewModelDatabaseKey}'",
                _currentDatabaseKey, clipListViewModel?.CurrentDatabaseKey);

            MessageBox.Show("Database key not available. Please select a collection first.",
                "Error", MessageBoxButton.OK, MessageBoxImage.Warning);

            return;
        }

        _logger.LogDebug("Using database key: '{DatabaseKey}', Clip ID: {ClipId}, Clip CollectionId: {CollectionId}",
            databaseKey, SelectedItem.Id, SelectedItem.CollectionId);

        var app = (App)Application.Current;
        var renameViewModel = (RenameClipDialogViewModel?)app.ServiceProvider.GetService(typeof(RenameClipDialogViewModel));
        if (renameViewModel == null)
            return;

        // Get existing shortcut if any (handle table not existing gracefully)
        Shortcut? existingShortcut = null;
        if (_shortcutService != null)
        {
            try
            {
                existingShortcut = await _shortcutService.GetByClipIdAsync(databaseKey, SelectedItem.Id);
            }
            catch (Exception ex) when (ex.Message.Contains("no such table"))
            {
                // ShortCut table doesn't exist yet - this is OK, just means no shortcuts have been created
                // The table will be created automatically when the first shortcut is saved
            }
        }

        await renameViewModel.InitializeAsync(
            SelectedItem.Id,
            databaseKey,
            SelectedItem.Title,
            existingShortcut?.Nickname);

        var dialog = new RenameClipDialog
        {
            DataContext = renameViewModel,
            Owner = Application.Current.GetDialogOwner(),
        };

        if (dialog.ShowDialog() == true)
        {
            // Message will be sent by the ViewModel, which will trigger OnClipUpdated
            // and update the clip title + refresh the grid
        }
    }

    /// <summary>
    /// Handles ClipUpdatedMessage to refresh the grid when a clip is updated.
    /// </summary>
    private void OnClipUpdated(object recipient, ClipUpdatedMessage message)
    {
        // Find the clip in our collection
        var clip = Items.FirstOrDefault(p => p.Id == message.ClipId);
        if (clip == null)
            return;

        // An unlocked clip's title can come from an edit; a locked clip keeps its encrypted one
        if (message.Title != null && clip is { Encrypted: true, IsDecrypted: true })
            clip.Title = message.Title;

        // Update encryption menu state if the updated clip is selected
        if (SelectedItems.Any(p => p.Id == message.ClipId))
            UpdateEncryptionMenuState();

        // Refresh the row in the grid to update DisplayTitle
        Dispatcher.InvokeAsync(() =>
        {
            var rowHandle = ClipDataGrid.FindRow(clip);
            if (rowHandle != DataControlBase.InvalidRowHandle)
                ClipDataGrid.RefreshRow(rowHandle);

            if (!_quickPick.IsActive)
                return;

            var matchHandle = ShortcutsDataGrid.FindRow(clip);
            if (matchHandle != DataControlBase.InvalidRowHandle)
                ShortcutsDataGrid.RefreshRow(matchHandle);
        });
    }

    /// <summary>
    /// Enters shortcut mode by loading all shortcuts and displaying them.
    /// </summary>
    private async Task EnterShortcutModeAsync()
    {
        if (_shortcutService == null)
            return;

        _isInShortcutMode = true;
        _shortcutFilter = "."; // Start with just the period
        ShortcutFilterText = _shortcutFilter;

        // Show shortcuts grid and hide ClipDataGrid column headers
        ShortcutsPanel.Visibility = Visibility.Visible;
        ClipTableView.ShowColumnHeaders = false;

        // Load all shortcuts from all databases
        var shortcuts = await _shortcutService.GetAllFromAllDatabasesAsync();
        if (shortcuts.Count == 0)
        {
            // No shortcuts exist, exit mode
            ExitShortcutMode();
            return;
        }

        // Send status message
        _messenger.Send(new ShortcutModeStatusMessage(true, _shortcutFilter, shortcuts.Count));

        // Load clips for shortcuts and display them
        await DisplayShortcutsAsync(shortcuts);
    }

    /// <summary>
    /// Filters shortcuts based on the current filter string.
    /// </summary>
    private async Task FilterShortcutsAsync()
    {
        if (_shortcutService == null)
            return;

        // Get shortcuts matching the prefix from all databases
        var shortcuts = await _shortcutService.GetByNicknamePrefixFromAllDatabasesAsync(_shortcutFilter);

        // Send status message with updated count (even if 0)
        _messenger.Send(new ShortcutModeStatusMessage(true, _shortcutFilter, shortcuts.Count));

        // Display shortcuts (will show empty grid if no matches)
        await DisplayShortcutsAsync(shortcuts);
    }

    /// <summary>
    /// Displays clips associated with shortcuts.
    /// </summary>
    private async Task DisplayShortcutsAsync(IReadOnlyList<(string DatabaseKey, Shortcut Shortcut)> shortcuts)
    {
        var app = (App)Application.Current;
        var clipService = (IClipService?)app.ServiceProvider.GetService(typeof(IClipService));
        if (clipService == null)
            return;

        // Load clips for each shortcut and wrap them in view models
        var shortcutViewModels = new List<ShortcutClipViewModel>();
        foreach (var (databaseKey, shortcut) in shortcuts)
        {
            // Get the clip from the correct database
            var clip = await clipService.GetByIdAsync(databaseKey, shortcut.ClipId);
            if (clip == null)
                continue;

            // Create view model wrapper without modifying the original clip
            var viewModel = new ShortcutClipViewModel(clip, shortcut.Nickname, databaseKey, shortcut.Id);
            shortcutViewModels.Add(viewModel);
        }

        // Populate ShortcutClips collection for the shortcuts grid
        ShortcutClips.Clear();
        foreach (var item in shortcutViewModels.OrderBy(p => p.DisplayTitle))
            ShortcutClips.Add(item);

        // If there's only one shortcut, automatically push it to clipboard
        // This handles the case where CurrentItemChanged doesn't fire when re-selecting the same item
        if (shortcutViewModels.Count == 1)
        {
            var vm = shortcutViewModels[0];
            _logger.LogDebug("Single shortcut - automatically pushing to clipboard: {ClipId}", vm.Clip.Id);
            if (_currentClipWriter != null)
                await _currentClipWriter.MakeCurrentAsync(vm.DatabaseKey, vm.Clip.Id);
        }
    }

    /// <summary>
    /// Exits shortcut mode and hides the shortcuts grid.
    /// </summary>
    private void ExitShortcutMode()
    {
        _isInShortcutMode = false;
        _shortcutFilter = string.Empty;
        ShortcutFilterText = string.Empty;

        // Send message that shortcut mode has ended
        _messenger.Send(new ShortcutModeStatusMessage(false, string.Empty, 0));

        // Hide shortcuts grid and show ClipDataGrid column headers
        ShortcutsPanel.Visibility = Visibility.Collapsed;
        ClipTableView.ShowColumnHeaders = true;

        // Clear ShortcutClips collection
        ShortcutClips.Clear();
    }

    /// <summary>
    /// Converts a Key to its character representation.
    /// </summary>
    private static string? GetCharacterFromKey(Key key, ModifierKeys modifiers)
    {
        // Handle letters
        if (key is >= Key.A and <= Key.Z)
        {
            var letter = (char)('a' + (key - Key.A));
            return modifiers.HasFlag(ModifierKeys.Shift)
                ? letter.ToString().ToUpper()
                : letter.ToString();
        }

        // Handle numbers
        if (key is >= Key.D0 and <= Key.D9)
            return ((char)('0' + (key - Key.D0))).ToString();

        // Handle numpad
        if (key is >= Key.NumPad0 and <= Key.NumPad9)
            return ((char)('0' + (key - Key.NumPad0))).ToString();

        // Handle special characters commonly used in shortcuts
        return key switch
        {
            Key.OemPeriod => ".",
            Key.OemMinus => "-",
            Key.OemPlus => "+",
            Key.Space => " ",
            var _ => null,
        };
    }

    /// <summary>
    /// Sets the current database key for shortcut operations.
    /// </summary>
    public void SetDatabaseKey(string? databaseKey) => _currentDatabaseKey = databaseKey;

    /// <summary>
    /// Called when ClipDataGrid is loaded. Sets keyboard focus on the grid to enable keyboard shortcuts.
    /// </summary>
    private void ClipDataGrid_Loaded(object sender, RoutedEventArgs e)
    {
        // Set focus on the grid to enable keyboard shortcuts like period key
        ClipDataGrid.Focus();
    }

    /// <summary>
    /// Synchronizes column widths between ShortcutsDataGrid and ClipDataGrid.
    /// Called when ShortcutsDataGrid is loaded.
    /// </summary>
    private void ShortcutsDataGrid_Loaded(object sender, RoutedEventArgs e)
    {
        if (ShortcutsDataGrid.Columns.Count != ClipDataGrid.Columns.Count)
            return;

        // Bind column widths bidirectionally
        for (var i = 0; i < ShortcutsDataGrid.Columns.Count; i++)
        {
            BindingOperations.SetBinding(
                ShortcutsDataGrid.Columns[i],
                BaseColumn.WidthProperty,
                new Binding("ActualWidth")
                {
                    Source = ClipDataGrid.Columns[i],
                    Mode = BindingMode.OneWay,
                });

            BindingOperations.SetBinding(
                ClipDataGrid.Columns[i],
                BaseColumn.WidthProperty,
                new Binding("ActualWidth")
                {
                    Source = ShortcutsDataGrid.Columns[i],
                    Mode = BindingMode.OneWay,
                });
        }
    }

    /// <summary>
    /// Handles double-click on a clip row for Universal QuickPaste.
    /// </summary>
    private async void ClipDataGrid_RowDoubleClick(object sender, RowDoubleClickEventArgs e)
    {
        if (_preferences.QuickPastePasteOnDoubleClick)
            await TriggerQuickPasteAsync();
    }

    /// <summary>
    /// Triggers Universal QuickPaste for the currently selected clip.
    /// Pastes the clip to the auto-targeted application using QuickPasteService.
    /// </summary>
    private async Task TriggerQuickPasteAsync()
    {
        if (_quickPasteService == null)
        {
            _logger.LogDebug("QuickPaste services not available");
            return;
        }

        var selectedClip = SelectedItem;
        if (selectedClip == null)
        {
            _logger.LogDebug("QuickPaste: No clip selected");
            return;
        }

        // Determine database key
        var databaseKey = _currentDatabaseKey;
        if (string.IsNullOrEmpty(databaseKey))
        {
            // Try to get from ViewModel context
            if (DataContext is ClipListViewModel clipListVm)
                databaseKey = clipListVm.CurrentDatabaseKey;
            else if (DataContext is ExplorerWindowViewModel explorerVm)
                databaseKey = explorerVm.PrimaryClipList.CurrentDatabaseKey;
        }

        if (string.IsNullOrEmpty(databaseKey))
        {
            _logger.LogDebug("QuickPaste: No database key available");
            return;
        }

        try
        {
            _logger.LogDebug("QuickPaste: Pasting clip {ClipId} to target application", selectedClip.Id);

            // QuickPaste loads the clip's content itself
            var success = await _quickPasteService.PasteClipAsync(databaseKey, selectedClip);
            if (success)
                _logger.LogDebug("QuickPaste: Paste successful");
            else
                _logger.LogDebug("QuickPaste: Paste failed - no target or operation failed");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "QuickPaste error");
        }
    }

    private void EncryptClips_Click(object sender, RoutedEventArgs e)
    {
        var clipIds = SelectedItems.Select(p => p.Id).ToList();
        _messenger.Send(new EncryptClipsRequestedEvent(clipIds));
    }

    private void DecryptClips_Click(object sender, RoutedEventArgs e)
    {
        var clipIds = SelectedItems.Select(p => p.Id).ToList();
        _messenger.Send(new DecryptClipsRequestedEvent(clipIds));
    }

    private void LockClips_Click(object sender, RoutedEventArgs e)
    {
        var clipIds = SelectedItems.Select(p => p.Id).ToList();
        _messenger.Send(new LockClipsRequestedEvent(clipIds));
    }

    private void CopyToLocal_Click(object sender, RoutedEventArgs e)
    {
        var clipIds = SelectedItems.Select(p => p.Id).ToList();
        _messenger.Send(new CopyToLocalRequestedEvent(clipIds, GetClipListViewModel()?.CurrentDatabaseKey));
    }

    /// <summary>
    /// Shows Copy to local only while the list shows a Remote Database.
    /// </summary>
    private void ClipContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.ContextMenu menu)
            return;

        var isRemote = GetClipListViewModel()?.IsRemoteDatabase == true;
        foreach (var item in menu.Items.OfType<FrameworkElement>().Where(p => Equals(p.Tag, "CopyToLocal")))
            item.Visibility = isRemote ? Visibility.Visible : Visibility.Collapsed;

        // Un Delete restores clips from the Trash, so it is offered for deleted clips only
        var hasDeletedClips = SelectedItems.Any(p => p.Del);
        foreach (var item in menu.Items.OfType<FrameworkElement>().Where(p => Equals(p.Tag, "UnDelete")))
            item.IsEnabled = hasDeletedClips;

        // QuickPaste > Select Formatting String lists the formatting strings as they are now
        var app = (App)Application.Current;
        var configurationService = app.ServiceProvider.GetService<IConfigurationService>();
        if (configurationService == null || _quickPasteService == null)
            return;

        foreach (var item in FindMenuItems(menu.Items, "SelectFormattingString"))
            FormattingStringMenu.Populate(item, configurationService, _quickPasteService);
    }

    private static IEnumerable<MenuItem> FindMenuItems(System.Windows.Controls.ItemCollection items, string tag)
    {
        foreach (var item in items.OfType<MenuItem>())
        {
            if (Equals(item.Tag, tag))
                yield return item;

            foreach (var child in FindMenuItems(item.Items, tag))
                yield return child;
        }
    }

    private ClipListViewModel? GetClipListViewModel() => DataContext switch
    {
        ClipListViewModel clipListVm => clipListVm,
        ExplorerWindowViewModel explorerVm => explorerVm.PrimaryClipList,
        var _ => null,
    };
}
