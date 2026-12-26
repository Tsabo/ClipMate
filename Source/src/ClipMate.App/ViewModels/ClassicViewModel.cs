using System.Collections.ObjectModel;
using ClipMate.App.Services;
using ClipMate.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for ClipMate Classic window with collapsible clip list.
/// Features auto-collapse and dropdown/tack state management.
/// Delegates menu commands to MainMenuViewModel.
/// </summary>
public partial class ClassicViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isDroppedDown;

    [ObservableProperty]
    private bool _isTacked;

    [ObservableProperty]
    private Clip? _selectedClip;

    [ObservableProperty]
    private ObservableCollection<Clip> _selectedClips = [];

    [ObservableProperty]
    private bool _shouldCloseWindow;

    /// <summary>
    /// Whether the preview shows the text editor's toolbar.
    /// </summary>
    [ObservableProperty]
    private bool _showsEditorToolbar;

    /// <summary>
    /// The window's View > Visibility, set by the window once it exists.
    /// </summary>
    [ObservableProperty]
    private WindowVisibilityController? _windowVisibility;

    public ClassicViewModel(MainMenuViewModel mainMenu,
        QuickPasteToolbarViewModel quickPasteToolbarViewModel,
        ClipLists clipLists,
        CollectionTreeViewModel collectionTree)
    {
        MainMenu = mainMenu ?? throw new ArgumentNullException(nameof(mainMenu));
        QuickPasteToolbarViewModel = quickPasteToolbarViewModel ?? throw new ArgumentNullException(nameof(quickPasteToolbarViewModel));
        ClipLists = clipLists ?? throw new ArgumentNullException(nameof(clipLists));
        CollectionTree = collectionTree ?? throw new ArgumentNullException(nameof(collectionTree));

        // Ensure database list is up-to-date for dynamic menus
        MainMenu.RefreshLoadedDatabases();
    }

    /// <summary>
    /// Shared main menu ViewModel.
    /// </summary>
    public MainMenuViewModel MainMenu { get; }

    /// <summary>
    /// ViewModel for the QuickPaste toolbar.
    /// </summary>
    public QuickPasteToolbarViewModel QuickPasteToolbarViewModel { get; }

    /// <summary>
    /// The clip lists, and which one is in use.
    /// </summary>
    public ClipLists ClipLists { get; }

    /// <summary>
    /// The list of the active collection.
    /// </summary>
    public ClipListViewModel ClipListViewModel => ClipLists.Main;

    /// <summary>
    /// The second list, tacked to a collection of its own.
    /// </summary>
    public TackedClipListViewModel? SecondClipList => ClipLists.Second as TackedClipListViewModel;

    /// <summary>
    /// The collections. The selected one is the active collection.
    /// </summary>
    public CollectionTreeViewModel CollectionTree { get; }

    /// <summary>
    /// Whether the second list shows.
    /// </summary>
    [ObservableProperty]
    private bool _hasSecondList;

    /// <summary>
    /// Collection of available collections.
    /// </summary>
    public ObservableCollection<string> Collections { get; } = ["Inbox", "Safe", "Overflow", "Samples", "Trash Can"];

    // ==========================
    // Window State Commands
    // ==========================

    [RelayCommand]
    private void ToggleDropDown() => IsDroppedDown = !IsDroppedDown;

    [RelayCommand]
    private void ToggleTack() => IsTacked = !IsTacked;

    [RelayCommand]
    private void CloseWindow() => ShouldCloseWindow = true;
}
