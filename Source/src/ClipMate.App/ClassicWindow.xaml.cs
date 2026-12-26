using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Threading;
using ClipMate.App.Controls;
using ClipMate.App.Helpers;
using ClipMate.App.Models.TreeNodes;
using ClipMate.App.Services;
using ClipMate.App.ViewModels;
using ClipMate.App.Views.Dialogs;
using ClipMate.Core.Events;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data.Services;
using CommunityToolkit.Mvvm.Messaging;
using DevExpress.Xpf.Bars;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Application = System.Windows.Application;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace ClipMate.App;

/// <summary>
/// ClipMate Classic window with complete menu, toolbar, and clip list.
/// Features View > Visibility (Always On Top, Normal, Auto-Hide) and TOML configuration persistence for window state.
/// </summary>
public partial class ClassicWindow : IWindow, IRecipient<ShowSearchWindowEvent>
{
    private readonly IActiveWindowService _activeWindowService;
    private readonly ICollectionService _collectionService;
    private readonly IConfigurationService _configurationService;
    private readonly IDatabaseManager _databaseManager;
    private readonly bool _isHotkeyTriggered;
    private readonly ILogger<ClassicWindow>? _logger;
    private readonly IMessenger _messenger;
    private readonly IQuickPasteService _quickPasteService;
    private readonly ISearchService _searchService;
    private readonly SearchViewModel _searchViewModel;
    private readonly IServiceProvider _serviceProvider;
    private readonly ITemplateService _templateService;
    private readonly ToolbarLayout _toolbarLayout;
    private readonly ClassicViewModel _viewModel;
    private ClassicDropDown? _dropDown;
    private ClipViewerControl? _preview;

    public ClassicWindow(ClassicViewModel viewModel, SearchViewModel searchViewModel, IConfigurationService configurationService, ISearchService searchService, ICollectionService collectionService,
        IServiceProvider serviceProvider, IMessenger messenger, IActiveWindowService activeWindowService, IDatabaseManager databaseManager, ITemplateService templateService,
        WindowVisibilityControllerFactory visibilityFactory, IQuickPasteService quickPasteService, bool isHotkeyTriggered = false, ILogger<ClassicWindow>? logger = null)
    {
        InitializeComponent();
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _searchViewModel = searchViewModel ?? throw new ArgumentNullException(nameof(searchViewModel));
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _searchService = searchService ?? throw new ArgumentNullException(nameof(searchService));
        _collectionService = collectionService ?? throw new ArgumentNullException(nameof(collectionService));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _activeWindowService = activeWindowService ?? throw new ArgumentNullException(nameof(activeWindowService));
        _databaseManager = databaseManager ?? throw new ArgumentNullException(nameof(databaseManager));
        _templateService = templateService ?? throw new ArgumentNullException(nameof(templateService));
        _quickPasteService = quickPasteService ?? throw new ArgumentNullException(nameof(quickPasteService));
        _isHotkeyTriggered = isHotkeyTriggered;
        _logger = logger;
        DataContext = _viewModel;
        _toolbarLayout = new ToolbarLayout(BarManager, SaveToolbar, _logger);

        // Register for events
        _messenger.Register(this);

        // Subscribe to close window flag
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;

        Activated += ClassicWindow_Activated;
        Loaded += ClassicWindow_Loaded;
        KeyDown += (_, e) => ClipDeleteKey.Handle(e, _viewModel.MainMenu.DeleteSelectedCommand);
        KeyDown += ClassicWindow_KeyDown;

        // Always On Top / Normal / Auto-Hide; Classic from the hotkey keeps its own, as it keeps its own position
        ArgumentNullException.ThrowIfNull(visibilityFactory);
        _viewModel.WindowVisibility = isHotkeyTriggered
            ? visibilityFactory.Create(this, p => p.ClassicHotkeyVisibility, "ClipMate Classic")
            : visibilityFactory.Create(this, p => p.ClassicVisibility, "ClipMate Classic");
    }

    private void ClassicWindow_KeyDown(object sender, KeyEventArgs e)
    {
        // Esc closes Classic, saving its position, as the close button does
        if (WindowEscapeKey.Handle(e, Close))
            _logger?.LogDebug("ClassicWindow closed with Esc");
    }

    private void ClassicWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _toolbarLayout.Start(_configurationService.Configuration.Preferences.ClassicToolbar);

        // Notify ViewModels to refresh their service-derived state now that window is loaded
        _messenger.Send(new StateRefreshRequestedEvent());
    }

    /// <summary>
    /// Handles ShowSearchWindowEvent to display the search dialog.
    /// </summary>
    public void Receive(ShowSearchWindowEvent message)
    {
        try
        {
            var logger = _serviceProvider.GetRequiredService<ILogger<SearchDialog>>();
            var dialog = new SearchDialog(_searchViewModel, _searchService, logger);
            dialog.CenterOnOwnerOrScreen(this.CanOwnDialogs() ? this : _activeWindowService.DialogOwner);
            dialog.ShowDialog();
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to show search window");
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ClassicViewModel.ShouldCloseWindow) when _viewModel.ShouldCloseWindow:
                Close();
                break;

            case nameof(ClassicViewModel.IsDroppedDown):
                ApplyDropDown();
                break;

            case nameof(ClassicViewModel.HasSecondList):
                ApplySecondList();
                break;

            case nameof(ClassicViewModel.ShowsEditorToolbar) when _preview != null:
                _preview.ShowsEditorToolbar = _viewModel.ShowsEditorToolbar;
                break;
        }
    }

    /// <summary>
    /// Drops Classic down, as its hotkey does.
    /// </summary>
    public void DropDown() => _viewModel.IsDroppedDown = true;

    private void ApplyDropDown()
    {
        if (_dropDown == null || _dropDown.IsDroppedDown == _viewModel.IsDroppedDown)
            return;

        if (!_viewModel.IsDroppedDown)
        {
            if (!_dropDown.RollUp())
                _viewModel.IsDroppedDown = true;

            return;
        }

        _dropDown.DropDown();
        ShowPreview();
        if (IsActive)
            _ = Dispatcher.InvokeAsync(FocusListInUse, DispatcherPriority.Input);
    }

    // Room for two lists of a few clips each, and their titles
    private const double _listMinimumHeight = 60;
    private const double _listMinimumHeightWithSecondList = 110;
    private const double _minimumHeightWithSecondList = 470;

    /// <summary>
    /// Opens or closes the second clip list, and remembers it.
    /// </summary>
    private void ApplySecondList()
    {
        if (_viewModel.SecondClipList is not { } list || _dropDown == null)
            return;

        var preferences = _configurationService.Configuration.Preferences;
        if (_viewModel.HasSecondList)
        {
            var share = double.IsFinite(preferences.ClassicSecondListShare)
                ? Math.Clamp(preferences.ClassicSecondListShare, 0.1, 0.9)
                : 0.5;

            FirstListRow.Height = new GridLength(1 - share, GridUnitType.Star);
            SecondListRow.Height = new GridLength(share, GridUnitType.Star);
            FirstListRow.MinHeight = SecondListRow.MinHeight = _listMinimumHeightWithSecondList;
            _dropDown.MinimumDroppedHeight = _minimumHeightWithSecondList;
            _ = OpenSecondListAsync(list);
        }
        else
        {
            KeepSecondListShare();
            FirstListRow.MinHeight = _listMinimumHeight;
            SecondListRow.MinHeight = 0;
            SecondListRow.Height = new GridLength(0);
            _dropDown.MinimumDroppedHeight = ClassicDropDown.DefaultMinimumHeight;
            _viewModel.ClipLists.Use(_viewModel.ClipLists.Main);
            list.Close();
        }

        if (preferences.ClassicSecondListIsOpen == _viewModel.HasSecondList)
            return;

        preferences.ClassicSecondListIsOpen = _viewModel.HasSecondList;
        _ = _configurationService.SaveAsync();
    }

    private async Task OpenSecondListAsync(TackedClipListViewModel list)
    {
        try
        {
            await list.OpenAsync();
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to open the second clip list");
        }
    }

    private void KeepSecondListShare()
    {
        var (first, second) = (FirstListRow.Height, SecondListRow.Height);
        if (second is { IsStar: true, Value: > 0 })
            _configurationService.Configuration.Preferences.ClassicSecondListShare = second.Value / (first.Value + second.Value);
    }

    private ClipListControl ListInUse => _viewModel.ClipLists.Current == _viewModel.ClipLists.Main
        ? ClipList
        : SecondClipList;

    private void FocusListInUse() => ListInUse.FocusList();

    /// <summary>
    /// Coming back to the window brings the keyboard to the list in use, not to the one that had it before.
    /// </summary>
    private void ClipList_FocusReturned(object? sender, EventArgs e) => _ = Dispatcher.InvokeAsync(FocusListInUse, DispatcherPriority.Input);

    private void ClipLists_CurrentChanged(object? sender, EventArgs e)
    {
        var other = ListInUse == ClipList
            ? SecondClipList
            : ClipList;

        if (other.IsKeyboardFocusWithin)
            FocusListInUse();
    }

    private void FirstListTitle_Click(object sender, RoutedEventArgs e)
    {
        var tree = _viewModel.CollectionTree;
        OpenCollectionMenu((ClipListTitle)sender, tree.SelectedNode, p => tree.SelectedNode = p, false);
    }

    private void SecondListTitle_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SecondClipList is not { } list)
            return;

        OpenCollectionMenu((ClipListTitle)sender, list.Node, async p =>
        {
            try
            {
                await list.TackAsync(p);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to show another collection in the second clip list");
            }
        }, true);
    }

    private void OpenCollectionMenu(ClipListTitle title, TreeNodeBase? current, Action<TreeNodeBase> select, bool includesTrash)
    {
        var menu = new PopupMenu { PlacementTarget = title.Anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        SelectCollectionMenu.Populate(menu, _viewModel.CollectionTree, current, select, includesTrash);
        menu.ShowPopup(title.Anchor);
    }

    /// <summary>
    /// Creates the preview the first time Classic drops down. From then on it follows the selected clip by itself.
    /// </summary>
    private void ShowPreview()
    {
        if (_preview != null)
            return;

        _preview = new ClipViewerControl { ShowsEditorToolbar = _viewModel.ShowsEditorToolbar };
        _preview.Loaded += Preview_Loaded;
        PreviewHost.Content = _preview;
    }

    private void Preview_Loaded(object sender, RoutedEventArgs e)
    {
        if (_preview == null)
            return;

        _preview.Loaded -= Preview_Loaded;
        var clips = _viewModel.ClipLists.Current;
        if (clips.SelectedClip is { } clip)
            _preview.Receive(new ClipSelectedEvent(clip, clips.CurrentDatabaseKey));
    }

    /// <summary>
    /// The Spacebar drops Classic down and rolls it up, except where it types a space or presses a button. Tab goes
    /// from one clip list to the other, as in ClipMate 7.
    /// </summary>
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab && GetListToTabTo() is { } list)
        {
            list.FocusList();
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Space || Keyboard.Modifiers != ModifierKeys.None || ClipList.IsTakingText || SecondClipList.IsTakingText)
            return;

        if (!ReferenceEquals(e.OriginalSource, this) && !IsInClipList(e.OriginalSource as DependencyObject))
            return;

        _viewModel.ToggleDropDownCommand.Execute(null);
        e.Handled = true;
    }

    /// <summary>
    /// The grid itself only gets there after a varying number of presses, so the lists' own Tab order isn't used.
    /// </summary>
    private ClipListControl? GetListToTabTo()
    {
        if (!_viewModel.HasSecondList || ClipList.IsTakingText || SecondClipList.IsTakingText)
            return null;

        if (Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
            return null;

        if (ClipList.IsKeyboardFocusWithin)
            return SecondClipList;

        return SecondClipList.IsKeyboardFocusWithin
            ? ClipList
            : null;
    }

    private bool IsInClipList(DependencyObject? source)
    {
        if (ClipDeleteKey.IsFromTextEditor(source))
            return false;

        for (var element = source; element != null; element = ClipDeleteKey.GetParent(element))
        {
            if (ReferenceEquals(element, ClipList) || ReferenceEquals(element, SecondClipList))
                return true;
        }

        return false;
    }

    private void Application_Deactivated(object? sender, EventArgs e) => RollUpUnlessNeeded();

    private void ClipList_DragEnded(object? sender, EventArgs e)
    {
        // Dropping clips in another program can give it focus before the drag is over
        if (ClassicDropDown.IsClipMateInactive())
            RollUpUnlessNeeded();
    }

    private void RollUpUnlessNeeded()
    {
        if (_dropDown is not { IsDroppedDown: true } || !IsVisible)
            return;

        if (_dropDown.StayDownReason(_viewModel.IsTacked, _quickPasteService.GetGoBackState(), ClipList.IsDragging || SecondClipList.IsDragging) is { } reason)
        {
            _logger?.LogDebug("Classic stays dropped down when ClipMate loses focus: {Reason}", reason);
            return;
        }

        _logger?.LogDebug("Classic rolled up: ClipMate lost focus");
        _viewModel.IsDroppedDown = false;
    }

    private void ClassicWindow_Activated(object? sender, EventArgs e)
    {
        // Mark Classic as the active window for event routing and dialog ownership
        _activeWindowService.ActiveWindow = ActiveWindowType.Classic;
        _activeWindowService.DialogOwner = this;

        // When main window is activated, bring any owned modal dialogs to front
        // This fixes the issue where dialogs can get hidden when switching between apps
        foreach (Window item in OwnedWindows)
        {
            if (!item.IsVisible || item.IsActive)
                continue;

            item.Activate();
            item.Topmost = true;
            item.Topmost = false; // Flash to bring to front
            break; // Only activate the top-most owned dialog
        }
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var config = _configurationService.Configuration.Preferences;

        // Load saved window state based on invocation mode
        var windowState = _isHotkeyTriggered
            ? config.ClassicWindowHotkey
            : config.ClassicWindowTaskbar;

        // Restore window position and size if saved
        if (windowState.Left.HasValue)
            Left = windowState.Left.Value;

        if (windowState.Top.HasValue)
            Top = windowState.Top.Value;

        if (windowState.Width.HasValue)
            Width = windowState.Width.Value;

        if (windowState.Height.HasValue)
            Height = windowState.Height.Value;

        PreviewRow.Height = new GridLength(Math.Max(config.ClassicPreviewHeight, PreviewRow.MinHeight));

        _viewModel.IsTacked = config.ClassicIsTacked;
        _viewModel.ShowsEditorToolbar = config.ClassicShowsEditorToolbar;

        // Its hotkey opens it dropped down. Otherwise it opens rolled up, unless it was tacked down (ClipMate 7).
        _viewModel.IsDroppedDown = _isHotkeyTriggered || config is { ClassicIsTacked: true, ClassicIsDroppedDown: true };
        UpdateLayout();
        _dropDown = new ClassicDropDown(this, SlimBar, DropDownPanel);
        if (_viewModel.IsDroppedDown)
        {
            _dropDown.DropDown();
            ShowPreview();
        }
        else
            ApplyDropDown();

        _viewModel.HasSecondList = config.ClassicSecondListIsOpen;
        foreach (var item in new[] { ClipList, SecondClipList })
        {
            item.DragEnded += ClipList_DragEnded;
            item.FocusReturned += ClipList_FocusReturned;
        }

        _viewModel.ClipLists.CurrentChanged += ClipLists_CurrentChanged;
        if (Application.Current is { } application)
            application.Deactivated += Application_Deactivated;
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        Activated -= ClassicWindow_Activated;
        _viewModel.ClipLists.CurrentChanged -= ClipLists_CurrentChanged;
        foreach (var item in new[] { ClipList, SecondClipList })
        {
            item.DragEnded -= ClipList_DragEnded;
            item.FocusReturned -= ClipList_FocusReturned;
        }

        if (Application.Current is { } application)
            application.Deactivated -= Application_Deactivated;

        // A window that never loaded has nothing to save
        if (_dropDown == null)
            return;

        var config = _configurationService.Configuration.Preferences;

        // Save window state based on invocation mode
        var windowState = _isHotkeyTriggered
            ? config.ClassicWindowHotkey
            : config.ClassicWindowTaskbar;

        // Save current window position and size, as they are when it is dropped down
        windowState.Left = Left;
        _dropDown.KeepSize();
        windowState.Top = _dropDown.Top;
        windowState.Width = ActualWidth;
        windowState.Height = _dropDown.DroppedHeight;

        config.ClassicIsTacked = _viewModel.IsTacked;
        config.ClassicIsDroppedDown = _viewModel.IsDroppedDown;
        config.ClassicShowsEditorToolbar = _viewModel.ShowsEditorToolbar;
        config.ClassicPreviewHeight = PreviewRow.Height.Value;

        // It stays remembered as open, but holds nothing while Classic is closed
        KeepSecondListShare();
        _viewModel.ClipLists.Use(_viewModel.ClipLists.Main);
        _viewModel.SecondClipList?.Close();

        _ = _configurationService.SaveAsync();
    }

    /// <summary>
    /// Fills Edit > QuickPaste > Select Formatting String with the formatting strings as they are now.
    /// </summary>
    private void SelectFormattingString_GetItemData(object sender, EventArgs e)
    {
        if (sender is not BarSubItem subItem)
            return;

        try
        {
            FormattingStringMenu.Populate(subItem, _configurationService, _serviceProvider.GetRequiredService<IQuickPasteService>());
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error populating Select Formatting String menu");
        }
    }

    /// <summary>
    /// Dynamically populates SQL Window dropdown when multiple databases are loaded.
    /// </summary>
    private void SqlWindowDropdown_GetItemData(object sender, EventArgs e)
    {
        if (sender is not BarSubItem subItem)
            return;

        try
        {
            subItem.ItemLinks.Clear();

            var databases = _databaseManager.GetLoadedDatabases().ToList();

            foreach (var item in databases)
            {
                var databaseKey = item.FilePath;
                var button = new BarButtonItem
                {
                    Content = item.Name,
                };

                button.ItemClick += (_, _) => _viewModel.MainMenu.ShowSqlWindowForDatabaseCommand.Execute(databaseKey);
                subItem.ItemLinks.Add(button);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error populating SQL Window dropdown");
        }
    }

    private void CustomizeToolbar_ItemClick(object sender, ItemClickEventArgs e) => _toolbarLayout.Customize();

    private void ResetToolbar_ItemClick(object sender, ItemClickEventArgs e) => _toolbarLayout.Reset();

    private void SaveToolbar(string layout)
    {
        _configurationService.Configuration.Preferences.ClassicToolbar = layout;
        _ = _configurationService.SaveAsync();
    }

    /// <summary>
    /// Fills the toolbar's Select Collection menu as it opens.
    /// </summary>
    private void SelectCollectionMenu_Opening(object? sender, CancelEventArgs e)
    {
        if (sender is PopupMenu menu)
            SelectCollectionMenu.Populate(menu, _serviceProvider.GetRequiredService<CollectionTreeViewModel>());
    }

    /// <summary>
    /// Dynamically populates Copy to Collection dropdown when opened.
    /// </summary>
    private void CopyToCollectionDropdown_GetItemData(object sender, EventArgs e)
    {
        if (sender is not BarSubItem subItem)
            return;

        try
        {
            subItem.ItemLinks.Clear();

            var databaseContexts = _databaseManager.CreateAllDatabaseContexts().ToList();

            // Create a dictionary mapping database keys to display names
            var databaseNames = _configurationService.Configuration.Databases
                .ToDictionary(p => p.Key, p => p.Value.Name, StringComparer.OrdinalIgnoreCase);

            if (databaseContexts.Count == 0)
                return;

            try
            {
                foreach (var (databaseKey, context) in databaseContexts)
                {
                    // Nothing can be copied or moved into a read-only Database
                    if (_configurationService.Configuration.IsDatabaseReadOnly(databaseKey))
                        continue;

                    // Get all collections from this database, then filter non-virtual in memory
                    var allCollections = context.Collections
                        .OrderBy(p => p.SortKey)
                        .ToList();

                    var collections = allCollections.Where(p => !p.IsVirtual).ToList();

                    if (collections.Count == 0)
                        continue;

                    // Add database header (disabled) if we have multiple databases
                    if (databaseContexts.Count > 1)
                    {
                        // Look up the database name using the database key
                        var databaseName = databaseNames.TryGetValue(databaseKey, out var name)
                            ? name
                            : databaseKey;

                        var dbHeader = new BarButtonItem { Content = databaseName, IsEnabled = false };
                        subItem.ItemLinks.Add(dbHeader);
                    }

                    // Add collection items
                    foreach (var item in collections)
                    {
                        var collectionId = item.Id; // Capture for closure
                        var targetDatabaseKey = databaseKey; // Capture database key for closure
                        var copyItem = new BarButtonItem
                        {
                            Content = item.Name,
                            Tag = (collectionId, targetDatabaseKey), // Store both collection ID and database key
                        };

                        copyItem.ItemClick += async (_, _) => await CopyToCollectionAsync(collectionId, targetDatabaseKey);
                        subItem.ItemLinks.Add(copyItem);
                    }

                    // Add separator between databases if we have multiple
                    if (databaseContexts.Count > 1 && databaseContexts.Last().DatabaseKey != databaseKey)
                        subItem.ItemLinks.Add(new BarItemSeparator());
                }
            }
            finally
            {
                // Dispose all contexts
                foreach (var (_, context) in databaseContexts)
                    context.Dispose();
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to populate Copy to Collection dropdown");
        }
    }

    /// <summary>
    /// Dynamically populates Move to Collection dropdown when opened.
    /// </summary>
    private void MoveToCollectionDropdown_GetItemData(object sender, EventArgs e)
    {
        if (sender is not BarSubItem subItem)
            return;

        try
        {
            subItem.ItemLinks.Clear();

            var databaseContexts = _databaseManager.CreateAllDatabaseContexts().ToList();

            // Create a dictionary mapping database keys to display names
            var databaseNames = _configurationService.Configuration.Databases
                .ToDictionary(p => p.Key, p => p.Value.Name, StringComparer.OrdinalIgnoreCase);

            if (databaseContexts.Count == 0)
                return;

            try
            {
                foreach (var (databaseKey, context) in databaseContexts)
                {
                    // Nothing can be copied or moved into a read-only Database
                    if (_configurationService.Configuration.IsDatabaseReadOnly(databaseKey))
                        continue;

                    // Get all collections from this database, then filter non-virtual in memory
                    var allCollections = context.Collections
                        .OrderBy(p => p.SortKey)
                        .ToList();

                    var collections = allCollections.Where(p => !p.IsVirtual).ToList();

                    if (collections.Count == 0)
                        continue;

                    // Add database header (disabled) if we have multiple databases
                    if (databaseContexts.Count > 1)
                    {
                        // Look up the database name using the database key
                        var databaseName = databaseNames.TryGetValue(databaseKey, out var name)
                            ? name
                            : databaseKey;

                        var dbHeader = new BarButtonItem { Content = databaseName, IsEnabled = false };
                        subItem.ItemLinks.Add(dbHeader);
                    }

                    // Add collection items
                    foreach (var item in collections)
                    {
                        var collectionId = item.Id; // Capture for closure
                        var targetDatabaseKey = databaseKey; // Capture database key for closure
                        var moveItem = new BarButtonItem
                        {
                            Content = item.Name,
                            Tag = (collectionId, targetDatabaseKey), // Store both collection ID and database key
                        };

                        moveItem.ItemClick += async (_, _) => await MoveToCollectionAsync(collectionId, targetDatabaseKey);
                        subItem.ItemLinks.Add(moveItem);
                    }

                    // Add separator between databases if we have multiple
                    if (databaseContexts.Count > 1 && databaseContexts.Last().DatabaseKey != databaseKey)
                        subItem.ItemLinks.Add(new BarItemSeparator());
                }
            }
            finally
            {
                // Dispose all contexts
                foreach (var (_, context) in databaseContexts)
                    context.Dispose();
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to populate Move to Collection dropdown");
        }
    }

    /// <summary>
    /// Dynamically populates Template dropdown when opened.
    /// </summary>
    private async void TemplateDropdown_GetItemData(object sender, EventArgs e)
    {
        if (sender is not BarSubItem subItem)
            return;

        try
        {
            subItem.ItemLinks.Clear();

            // "No Template" option (checked when active)
            var noTemplateItem = new BarCheckItem
            {
                Content = "No Template",
                IsChecked = _templateService.ActiveTemplate == null,
            };

            noTemplateItem.ItemClick += (_, _) => _viewModel.MainMenu.ManageTemplatesCommand.Execute(null);
            subItem.ItemLinks.Add(noTemplateItem);

            // Load and display template files
            var templates = await _templateService.GetAllTemplatesAsync();
            foreach (var item in templates)
            {
                var templateName = item.Name; // Capture for closure
                var templateItem = new BarCheckItem
                {
                    Content = item.Name,
                    IsChecked = _templateService.ActiveTemplate?.Name == item.Name,
                };

                templateItem.ItemClick += (_, _) => SelectTemplate(templateName);
                subItem.ItemLinks.Add(templateItem);
            }

            // Separator before commands
            subItem.ItemLinks.Add(new BarItemSeparator());

            // Refresh Template List
            var refreshItem = new BarButtonItem { Content = "Refresh Template List" };
            refreshItem.ItemClick += async (_, _) => await _templateService.RefreshTemplatesAsync();
            subItem.ItemLinks.Add(refreshItem);

            // Reset Sequence
            var resetSequenceItem = new BarButtonItem { Content = "Reset Sequence" };
            resetSequenceItem.ItemClick += (_, _) => _templateService.ResetSequenceCounter();
            subItem.ItemLinks.Add(resetSequenceItem);

            // Manage Templates
            var manageItem = new BarButtonItem { Content = "Manage Templates..." };
            manageItem.ItemClick += (_, _) => _viewModel.MainMenu.ManageTemplatesCommand.Execute(null);
            subItem.ItemLinks.Add(manageItem);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error populating Template dropdown");
        }
    }

    /// <summary>
    /// Copies selected clips to the specified collection.
    /// Supports both same-database and cross-database operations.
    /// </summary>
    private async Task CopyToCollectionAsync(Guid collectionId, string targetDatabaseKey)
    {
        try
        {
            var clipList = _viewModel.ClipLists.Current;
            var selectedClips = clipList.SelectedClips.ToList();
            if (selectedClips.Count == 0)
                return;

            var sourceDatabaseKey = clipList.CurrentDatabaseKey;
            if (string.IsNullOrEmpty(sourceDatabaseKey))
                return;

            // Copying clips of a Remote Database is Copy to local
            if (clipList.IsRemoteDatabase)
            {
                _messenger.Send(new CopyToLocalRequestedEvent(selectedClips.Select(p => p.Id).ToList(), sourceDatabaseKey,
                    targetDatabaseKey, collectionId));

                return;
            }

            var clipService = _serviceProvider.GetRequiredService<IClipService>();

            foreach (var item in selectedClips)
            {
                // Check if cross-database operation
                if (sourceDatabaseKey == targetDatabaseKey)
                {
                    // Same database - use simple copy
                    await clipService.CopyClipAsync(sourceDatabaseKey, item.Id, collectionId);
                }
                else
                {
                    // Cross-database - copy with ClipData and blobs
                    await clipService.CopyClipCrossDatabaseAsync(sourceDatabaseKey, item.Id, targetDatabaseKey, collectionId);
                }
            }

            _messenger.Send(new ReloadClipsRequestedEvent());
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error copying clips");
        }
    }

    /// <summary>
    /// Moves selected clips to the specified collection.
    /// Supports both same-database and cross-database operations.
    /// </summary>
    private async Task MoveToCollectionAsync(Guid collectionId, string targetDatabaseKey)
    {
        try
        {
            var clipList = _viewModel.ClipLists.Current;
            var selectedClips = clipList.SelectedClips.ToList();
            if (selectedClips.Count == 0)
                return;

            var sourceDatabaseKey = clipList.CurrentDatabaseKey;
            if (string.IsNullOrEmpty(sourceDatabaseKey))
                return;

            // A read-only Database's clips can be copied, never moved
            if (clipList.IsReadOnly)
            {
                _messenger.Send(new StatusUpdateEvent(DatabaseMessages.ReadOnly, true));
                return;
            }

            var clipService = _serviceProvider.GetRequiredService<IClipService>();

            foreach (var item in selectedClips)
            {
                // Check if cross-database operation
                if (sourceDatabaseKey == targetDatabaseKey)
                {
                    // Same database - use simple move
                    await clipService.MoveClipAsync(sourceDatabaseKey, item.Id, collectionId);
                }
                else
                {
                    // Cross-database - move with ClipData and blobs
                    await clipService.MoveClipCrossDatabaseAsync(sourceDatabaseKey, item.Id, targetDatabaseKey, collectionId);
                }
            }

            _messenger.Send(new ReloadClipsRequestedEvent());
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error moving clips");
        }
    }

    /// <summary>
    /// Selects a template for clip merging.
    /// </summary>
    private async void SelectTemplate(string? templateName)
    {
        await _templateService.SetActiveTemplateAsync(templateName);
    }
}
