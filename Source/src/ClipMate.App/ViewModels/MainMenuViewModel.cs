using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using ClipMate.App.Models.TreeNodes;
using ClipMate.App.Services;
using ClipMate.App.Views.Dialogs;
using ClipMate.Core.Events;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data.Services;
using ClipMate.Platform.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using IMessenger = CommunityToolkit.Mvvm.Messaging.IMessenger;
using Application = System.Windows.Application;
using ScreenCaptureKind = ClipMate.Core.Models.ScreenCaptureKind;
using MessageBox = System.Windows.MessageBox;
using PrintPreviewDialog = ClipMate.App.Views.Dialogs.PrintPreviewDialog;
using Window = System.Windows.Window;

namespace ClipMate.App.ViewModels;

/// <summary>
/// Shared ViewModel for the main menu across both Explorer and Classic windows.
/// Contains all menu commands that are common to both window types.
/// </summary>
public partial class MainMenuViewModel : ObservableObject,
    IRecipient<StateRefreshRequestedEvent>,
    IRecipient<PowerPasteFragmentChangedEvent>,
    IDisposable
{
    private readonly IAppendMode _appendMode;
    private readonly ClipLists? _clipLists;
    private readonly IClipViewerWindowManager _clipViewerWindowManager;
    private readonly IClipboardService _clipboardService;
    private readonly CollectionTreeViewModel? _collectionTreeViewModel;
    private readonly IConfigurationService _configurationService;
    private readonly IMessenger _messenger;
    private readonly IPasteTarget _pasteTarget;
    private readonly IPasteTargetTracker _pasteTargetTracker;
    private readonly IPowerPaste _powerPaste;
    private readonly IQuickPasteService _quickPasteService;
    private readonly IServiceProvider _serviceProvider;
    private readonly IUndoService _undoService;

    /// <summary>
    /// Added to the window caption while Power Paste has a Fragment waiting, " [Fragment [text]]" as in ClipMate 7's
    /// caption; empty otherwise.
    /// </summary>
    [ObservableProperty]
    private string _fragmentCaption = string.Empty;

    /// <summary>
    /// Gets or sets whether GoBack is enabled for QuickPaste.
    /// When enabled, focus returns to ClipMate after pasting.
    /// </summary>
    [ObservableProperty]
    private bool _goBackEnabled;

    /// <summary>
    /// Gets whether there are multiple databases loaded (determines whether to show submenu).
    /// </summary>
    [ObservableProperty]
    private bool _hasMultipleDatabases;

    /// <summary>
    /// Gets or sets whether target is locked for QuickPaste.
    /// </summary>
    [ObservableProperty]
    private bool _isTargetLocked;

    /// <summary>
    /// Gets the current PowerPaste icon glyph based on state and direction.
    /// Shows PowerPaste (idle), PowerPasteUp, or PowerPasteDown.
    /// </summary>
    [ObservableProperty]
    private string _powerPasteIcon = Icons.PowerPaste;

    public MainMenuViewModel(IMessenger messenger,
        IUndoService undoService,
        IClipViewerWindowManager clipViewerWindowManager,
        IClipboardService clipboardService,
        IAppendMode appendMode,
        IPowerPaste powerPaste,
        IQuickPasteService quickPasteService,
        IPasteTarget pasteTarget,
        IPasteTargetTracker pasteTargetTracker,
        IServiceProvider serviceProvider,
        ClipLists? clipLists = null,
        CollectionTreeViewModel? collectionTreeViewModel = null)
    {
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _undoService = undoService ?? throw new ArgumentNullException(nameof(undoService));
        _undoService.LastChangeChanged += OnLastTextChangeChanged;
        _clipViewerWindowManager = clipViewerWindowManager ?? throw new ArgumentNullException(nameof(clipViewerWindowManager));
        _clipboardService = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));
        _appendMode = appendMode ?? throw new ArgumentNullException(nameof(appendMode));
        _powerPaste = powerPaste ?? throw new ArgumentNullException(nameof(powerPaste));
        _quickPasteService = quickPasteService ?? throw new ArgumentNullException(nameof(quickPasteService));
        GoBackEnabled = _quickPasteService.GetGoBackState();
        _pasteTarget = pasteTarget ?? throw new ArgumentNullException(nameof(pasteTarget));
        _pasteTargetTracker = pasteTargetTracker ?? throw new ArgumentNullException(nameof(pasteTargetTracker));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _clipLists = clipLists;
        _collectionTreeViewModel = collectionTreeViewModel;

        // Subscribe to PowerPaste state changes to update icon
        _powerPaste.StateChanged += OnPowerPasteStateChanged;

        // Explode, Loop and the Outbound Filter can also be changed on the Options dialog
        _configurationService = _serviceProvider.GetRequiredService<IConfigurationService>();
        _configurationService.Saved += OnConfigurationSaved;

        // Register for state refresh notifications
        _messenger.Register<StateRefreshRequestedEvent>(this);
        _messenger.Register<PowerPasteFragmentChangedEvent>(this);

        // Subscribe to selection changes to update CanExecute for collection commands
        if (_collectionTreeViewModel != null)
        {
            _collectionTreeViewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(CollectionTreeViewModel.SelectedNode))
                    return;

                AddCollectionCommand.NotifyCanExecuteChanged();
                DeleteCollectionCommand.NotifyCanExecuteChanged();
                ShowPropertiesCommand.NotifyCanExecuteChanged();
            };
        }

        // Subscribe to clip selection changes to update CanExecute for the commands that act on clips
        if (_clipLists == null)
            return;

        foreach (var item in _clipLists.All)
        {
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ClipListViewModel.SelectedClip))
                    UndoCommand.NotifyCanExecuteChanged();
            };

            item.SelectedClips.CollectionChanged += (_, _) => NotifySelectedClipsChanged();
        }

        _clipLists.CurrentChanged += (_, _) =>
        {
            UndoCommand.NotifyCanExecuteChanged();
            NotifySelectedClipsChanged();
        };
    }

    private void NotifySelectedClipsChanged()
    {
        EncryptClipsCommand.NotifyCanExecuteChanged();
        DecryptClipsCommand.NotifyCanExecuteChanged();
        LockClipsCommand.NotifyCanExecuteChanged();
        PrintCommand.NotifyCanExecuteChanged();
    }

    private ClipListViewModel? ClipList => _clipLists?.Current;

    /// <summary>
    /// Gets whether auto capture (clipboard monitoring) is currently active.
    /// This property is read directly from the clipboard service for live state.
    /// </summary>
    public bool IsAutoCapturing => _clipboardService.IsMonitoring;

    /// <summary>
    /// Gets whether Auto-Append mode is currently active.
    /// This property is read directly from the auto-append service for live state.
    /// </summary>
    public bool IsAutoAppendActive => _appendMode.IsActive;

    /// <summary>
    /// Gets whether the toolbar's Select Collection button opens its menu, instead of going to the next collection.
    /// </summary>
    public bool SelectCollectionShowsMenu =>
        _configurationService.Configuration.Preferences.CollectionIconClickBehavior == CollectionIconClickBehavior.MenuAppears;

    /// <summary>
    /// Gets whether QuickPrint is enabled (bypasses print preview dialog).
    /// This property is read directly from configuration for live state.
    /// </summary>
    public bool IsQuickPrintEnabled
    {
        get
        {
            var configService = _serviceProvider.GetRequiredService<IConfigurationService>();
            return configService.Configuration.Print.QuickPrintEnabled;
        }
    }

    /// <summary>
    /// Gets or sets whether Power Paste explodes clips into pieces: the saved PowerPasteExplode setting, which the menu,
    /// the toolbar and the Options dialog all show and every way of starting Power Paste uses.
    /// </summary>
    public bool IsExplodeMode
    {
        get => _configurationService.Configuration.Preferences.PowerPasteExplode;
        set => SetPreference(IsExplodeMode, value, p => p.PowerPasteExplode = value);
    }

    /// <summary>
    /// Gets or sets whether Power Paste starts over at the end of the sequence: the saved PowerPasteLoop setting.
    /// </summary>
    public bool IsLoopMode
    {
        get => _configurationService.Configuration.Preferences.PowerPasteLoop;
        set => SetPreference(IsLoopMode, value, p => p.PowerPasteLoop = value);
    }

    /// <summary>
    /// Gets or sets whether the Outbound Filter is on: the saved OutboundFilter setting, which the menu, the toolbar and
    /// the Options dialog all show. Turning it on or off puts the Current Clip back on the clipboard at once, filtered or
    /// whole, as ClipMate 7's Filter Outbound Clips does.
    /// </summary>
    public bool IsOutboundFilterEnabled
    {
        get => _configurationService.Configuration.Preferences.OutboundFilter;
        set
        {
            if (!SetPreference(IsOutboundFilterEnabled, value, p => p.OutboundFilter = value))
                return;

            _ = RewriteCurrentClipAsync();
        }
    }

    /// <summary>
    /// Gets the collection of loaded databases for dynamic menu generation.
    /// </summary>
    public ObservableCollection<DatabaseMenuItemViewModel> LoadedDatabases { get; } = [];

    /// <summary>
    /// Disposes the view model and unregisters from messenger.
    /// </summary>
    public void Dispose()
    {
        _messenger.UnregisterAll(this);
        _powerPaste.StateChanged -= OnPowerPasteStateChanged;
        _undoService.LastChangeChanged -= OnLastTextChangeChanged;
        _configurationService.Saved -= OnConfigurationSaved;
    }

    /// <summary>
    /// Power Paste has another Fragment waiting, or none.
    /// </summary>
    public void Receive(PowerPasteFragmentChangedEvent message) =>
        UiThread.Run(() => FragmentCaption = message.ClipId == null
            ? string.Empty
            : $" [{message.Title}]");

    /// <summary>
    /// Receives a notification when service state changes and refreshes all derived properties.
    /// </summary>
    public void Receive(StateRefreshRequestedEvent message)
    {
        // Refresh all service-derived state properties
        OnPropertyChanged(nameof(IsAutoCapturing));
        OnPropertyChanged(nameof(IsAutoAppendActive));
        OnPropertyChanged(nameof(HasMultipleDatabases));
        OnPropertyChanged(nameof(IsQuickPrintEnabled));
        GoBackEnabled = _quickPasteService.GetGoBackState();
    }

    private bool SetPreference(bool oldValue, bool newValue, Action<PreferencesConfiguration> apply)
    {
        if (oldValue == newValue)
            return false;

        apply(_configurationService.Configuration.Preferences);
        _ = _configurationService.SaveAsync();

        return true;
    }

    private async Task RewriteCurrentClipAsync()
    {
        try
        {
            await _serviceProvider.GetRequiredService<ICurrentClipWriter>().RewriteCurrentAsync();
        }
        catch (Exception ex)
        {
            _serviceProvider.GetRequiredService<ILogger<MainMenuViewModel>>().LogError(ex, "Could not put the Current Clip back on the clipboard");
        }
    }

    private void OnConfigurationSaved(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(IsExplodeMode));
        OnPropertyChanged(nameof(IsLoopMode));
        OnPropertyChanged(nameof(IsOutboundFilterEnabled));
        OnPropertyChanged(nameof(SelectCollectionShowsMenu));
    }

    /// <summary>
    /// Refreshes the loaded databases collection.
    /// Call this when databases are loaded/unloaded.
    /// </summary>
    public void RefreshLoadedDatabases()
    {
        var databaseManager = _serviceProvider.GetRequiredService<IDatabaseManager>();
        var databases = databaseManager.GetLoadedDatabases().ToList();

        LoadedDatabases.Clear();
        foreach (var item in databases)
            LoadedDatabases.Add(new DatabaseMenuItemViewModel(item.Name, GetDatabaseKey(item)));

        HasMultipleDatabases = databases.Count > 1;
    }

    /// <summary>
    /// Gets the database key from a DatabaseConfiguration.
    /// The key is the normalized file path (used for lookup).
    /// </summary>
    private static string GetDatabaseKey(DatabaseConfiguration config) => config.FilePath;

    // ==========================
    // File Menu Commands
    // ==========================

    [RelayCommand]
    private void CreateNewClip() => _messenger.Send(new CreateNewClipRequestedEvent(Guid.Empty));

    [RelayCommand]
    private void ClipProperties() => _messenger.Send(new ShowClipPropertiesRequestedEvent());

    [RelayCommand]
    private void RenameClip() => _messenger.Send(new RenameClipRequestedEvent(Guid.Empty, string.Empty));

    [RelayCommand]
    private void DeleteSelected() => _messenger.Send(new DeleteClipsRequestedEvent([]));

    [RelayCommand]
    private void UnDelete() => _messenger.Send(new RestoreClipsRequestedEvent());

    [RelayCommand]
    private void CopyToCollection() => _messenger.Send(new CopyToCollectionRequestedEvent([]));

    [RelayCommand]
    private void MoveToCollection() => _messenger.Send(new MoveToCollectionRequestedEvent([]));

    [RelayCommand]
    private void ExportClips() => _messenger.Send(new ExportToFilesRequestedEvent());

    [RelayCommand]
    private void ExportToXml() => _messenger.Send(new ExportToXmlRequestedEvent());

    [RelayCommand]
    private void ImportFromXml()
    {
        var vm = ActivatorUtilities.CreateInstance<XmlImportViewModel>(_serviceProvider);
        var dialog = new XmlImportDialog(vm)
        {
            Owner = Application.Current.GetDialogOwner(),
        };

        dialog.ShowDialog();
    }

    [RelayCommand(CanExecute = nameof(CanEncryptClips))]
    private void EncryptClips() => _messenger.Send(new EncryptClipsRequestedEvent([]));

    private bool CanEncryptClips() =>
        ClipList?.SelectedClips.Any(p => !p.Encrypted) == true;

    [RelayCommand(CanExecute = nameof(CanDecryptClips))]
    private void DecryptClips() => _messenger.Send(new DecryptClipsRequestedEvent([]));

    private bool CanDecryptClips() =>
        ClipList?.SelectedClips.Any(p => p.Encrypted) == true;

    [RelayCommand(CanExecute = nameof(CanLockClips))]
    private void LockClips() => _messenger.Send(new LockClipsRequestedEvent([]));

    private bool CanLockClips() =>
        ClipList?.SelectedClips.Any(p => p.IsDecrypted) == true;

    [RelayCommand]
    private void ForgetEncryptionKey() => _messenger.Send(new ForgetEncryptionKeyRequestedEvent());

    [RelayCommand(CanExecute = nameof(CanShowProperties))]
    private void ShowProperties() => _messenger.Send(new ShowCollectionPropertiesRequestedEvent());

    private bool CanShowProperties() => _collectionTreeViewModel?.CanShowProperties() ?? true;

    [RelayCommand(CanExecute = nameof(CanAddCollection))]
    private void AddCollection() => _messenger.Send(new AddCollectionRequestedEvent());

    private bool CanAddCollection() =>
        _collectionTreeViewModel?.SelectedNode is CollectionTreeNode or DatabaseTreeNode;

    [RelayCommand(CanExecute = nameof(CanDeleteCollection))]
    private void DeleteCollection() => _messenger.Send(new DeleteCollectionRequestedEvent());

    private bool CanDeleteCollection() =>
        _collectionTreeViewModel?.SelectedNode is CollectionTreeNode { Collection.IsSpecial: false } or VirtualCollectionTreeNode;

    [RelayCommand]
    private void ReloadCollection() => _messenger.Send(new ReloadCollectionRequestedEvent());

    [RelayCommand]
    private void ResequenceSortKeys() => _messenger.Send(new ResequenceSortKeysRequestedEvent());

    [RelayCommand]
    private void ActivateDatabase()
    {
        // Get the configuration service and database manager to find unloaded databases
        var configService = _serviceProvider.GetRequiredService<IConfigurationService>();
        var databaseManager = _serviceProvider.GetRequiredService<IDatabaseManager>();
        var loadedKeys = databaseManager.GetLoadedDatabases().Select(p => p.FilePath).ToHashSet();

        // Find databases that are configured but not loaded
        var inactiveDatabases = configService.Configuration.Databases.Values
            .Where(p => !loadedKeys.Contains(p.FilePath))
            .ToList();

        if (inactiveDatabases.Count == 0)
        {
            _messenger.Send(new StatusUpdateEvent("All databases are already active"));
            return;
        }

        // For now, activate the first inactive database
        // TODO: Could show a picker dialog if multiple inactive databases exist
        var database = inactiveDatabases.First();
        _messenger.Send(new ActivateDatabaseRequestedEvent(database.FilePath));
    }

    [RelayCommand]
    private void DeactivateDatabase()
    {
        // Get the database manager and show active databases
        var databaseManager = _serviceProvider.GetRequiredService<IDatabaseManager>();
        var databases = databaseManager.GetLoadedDatabases().ToList();

        if (databases.Count <= 1)
        {
            _messenger.Send(new StatusUpdateEvent("Cannot deactivate the only active database"));
            return;
        }

        // For now, deactivate the last loaded database (not the first/primary one)
        // TODO: Could show a picker dialog if multiple databases are loaded
        var database = databases.Last();
        _messenger.Send(new DeactivateDatabaseRequestedEvent(database.FilePath));
    }

    // Database Maintenance submenu
    [RelayCommand]
    private void BackupDatabase() => _messenger.Send(new BackupDatabaseRequestedEvent());

    [RelayCommand]
    private void RestoreDatabase() => _messenger.Send(new RestoreDatabaseRequestedEvent());

    [RelayCommand]
    private void EmptyTrash() => _messenger.Send(new EmptyTrashRequestedEvent());

    [RelayCommand]
    private void SimpleRepair() => _messenger.Send(new SimpleRepairRequestedEvent());

    [RelayCommand]
    private void ComprehensiveRepair() => _messenger.Send(new ComprehensiveRepairRequestedEvent());

    [RelayCommand]
    private void RunCleanupNow() => _messenger.Send(new RunCleanupNowRequestedEvent());

    [RelayCommand(CanExecute = nameof(CanPrint))]
    private async Task Print()
    {
        var selectedClipIds = ClipList?.SelectedClips
            .Select(p => p.Id)
            .ToList() ?? [];

        var databaseKey = ClipList?.CurrentDatabaseKey ?? string.Empty;

        if (selectedClipIds.Count > 0 && !string.IsNullOrEmpty(databaseKey))
        {
            // Get print configuration
            var configService = _serviceProvider.GetRequiredService<IConfigurationService>();
            var printConfig = configService.Configuration.Print;

            // Check if QuickPrint is enabled
            if (printConfig.QuickPrintEnabled)
            {
                // QuickPrint: Generate report and print directly without preview
                try
                {
                    await _serviceProvider.GetRequiredService<IClipPrinter>().PrintAsync(selectedClipIds, databaseKey);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        $"Failed to print: {ex.Message}",
                        "Print Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
            else
            {
                // Normal print: Show preview dialog
                var dialog = _serviceProvider.GetRequiredService<PrintPreviewDialog>();

                // Pass clips to dialog
                await dialog.SetClips(selectedClipIds, databaseKey, printConfig);

                // Show the dialog
                var activeWindowService = _serviceProvider.GetRequiredService<IActiveWindowService>();
                dialog.Owner = activeWindowService.DialogOwner;
                dialog.ShowDialog();
            }
        }
    }

    private bool CanPrint() => ClipList?.SelectedClips.Any() == true;

    [RelayCommand]
    private async Task EnableQuickPrint()
    {
        // Toggle QuickPrint setting
        var configService = _serviceProvider.GetRequiredService<IConfigurationService>();
        configService.Configuration.Print.QuickPrintEnabled = !configService.Configuration.Print.QuickPrintEnabled;
        await configService.SaveAsync();

        // Notify property changed for menu checkbox binding
        OnPropertyChanged(nameof(IsQuickPrintEnabled));
    }

    [RelayCommand]
    private void PrintOptions() => _messenger.Send(new OpenOptionsDialogEvent("Print"));

    [RelayCommand]
    private void Exit() => _messenger.Send(new ExitApplicationEvent());

    // ==========================
    // Edit Menu Commands
    // ==========================

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => _messenger.Send(new UndoTextChangeRequestedEvent());

    /// <summary>
    /// Undo is offered only while a clip it would change is selected, so it never changes one the user isn't looking at.
    /// </summary>
    private bool CanUndo() =>
        ClipList != null && _undoService.LastChange?.Includes(ClipList.CurrentDatabaseKey, ClipList.SelectedClip?.Id) == true;

    private void OnLastTextChangeChanged(object? sender, EventArgs e) => UiThread.Run(UndoCommand.NotifyCanExecuteChanged);

    [RelayCommand]
    private void SelectAll() => _messenger.Send(new SelectAllClipsRequestedEvent());

    [RelayCommand]
    private async Task CaptureSpecialAsync()
    {
        var reading = await _clipboardService.ReadClipboardAsync();
        if (reading == null || reading.Formats.Count == 0)
        {
            MessageBox.Show("There is nothing on the clipboard to capture.", "Capture Special", MessageBoxButton.OK, MessageBoxImage.Information);

            return;
        }

        var viewModel = new CaptureSpecialViewModel(reading);
        var dialog = new CaptureSpecialDialog(viewModel)
        {
            Owner = _serviceProvider.GetRequiredService<IActiveWindowService>().DialogOwner,
        };

        if (dialog.ShowDialog() == true && viewModel.SelectedFormatNames.Count > 0)
            _messenger.Send(new CaptureSpecialRequestedEvent(reading, viewModel.SelectedFormatNames));
    }

    [RelayCommand]
    private void ScreenCaptureArea() => _messenger.Send(new ScreenCaptureRequestedEvent(ScreenCaptureKind.Area));

    [RelayCommand]
    private void ScreenCaptureObject() => _messenger.Send(new ScreenCaptureRequestedEvent(ScreenCaptureKind.Object));

    [RelayCommand]
    private void ScreenCaptureDesktop() => _messenger.Send(new ScreenCaptureRequestedEvent(ScreenCaptureKind.Desktop));

    [RelayCommand]
    private void ScreenCaptureCurrentScreen() => _messenger.Send(new ScreenCaptureRequestedEvent(ScreenCaptureKind.CurrentScreen));

    [RelayCommand]
    private void ScreenCaptureCurrentScreenWithCursor() =>
        _messenger.Send(new ScreenCaptureRequestedEvent(ScreenCaptureKind.CurrentScreenWithCursor));

    // The menu passes the monitor's number as text
    [RelayCommand]
    private void ScreenCaptureMonitor(string? number)
    {
        if (!int.TryParse(number, out var monitorNumber))
        {
            _serviceProvider.GetRequiredService<ILogger<MainMenuViewModel>>().LogDebug("Screen capture of a monitor skipped: '{Number}' is not a monitor number", number);

            return;
        }

        _messenger.Send(new ScreenCaptureRequestedEvent(ScreenCaptureKind.Monitor, monitorNumber));
    }

    [RelayCommand]
    private void AppendClips() => _messenger.Send(new AppendClipsRequestedEvent());

    [RelayCommand]
    private void CleanUpText() => _messenger.Send(new CleanUpTextRequestedEvent());

    // Ctrl removes the first character of each line whatever it is, as in ClipMate 7
    [RelayCommand]
    private void ShiftLeft() =>
        _messenger.Send(new ShiftTextRequestedEvent(false, Keyboard.Modifiers.HasFlag(ModifierKeys.Control)));

    [RelayCommand]
    private void ShiftRight() => _messenger.Send(new ShiftTextRequestedEvent(true));

    [RelayCommand]
    private void RemoveLineBreaks()
    {
        // Ctrl without Alt, so that the Ctrl+Alt+B shortcut isn't taken for it
        var modifiers = Keyboard.Modifiers;
        var removeAll = modifiers.HasFlag(ModifierKeys.Control) && !modifiers.HasFlag(ModifierKeys.Alt);
        _messenger.Send(new RemoveLineBreaksRequestedEvent(removeAll, modifiers.HasFlag(ModifierKeys.Shift)));
    }

    [RelayCommand]
    private void CheckSpelling()
    {
        var request = new CheckSpellingRequestedEvent();
        _messenger.Send(request);
        if (!request.Handled)
        {
            MessageBox.Show("Show the clip's text in the editor (View > View Clip, or the Text tab) to check its spelling.",
                "Check Spelling", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    [RelayCommand]
    private void ChangeTitle() => _messenger.Send(new RenameClipRequestedEvent(Guid.Empty, string.Empty));

    [RelayCommand]
    private void StripNonText() => _messenger.Send(new StripNonTextRequestedEvent());

    // Case conversion commands
    [RelayCommand]
    private void ToUpperCase() => _messenger.Send(new CaseConversionRequestedEvent(CaseConversionType.Upper));

    [RelayCommand]
    private void ToLowerCase() => _messenger.Send(new CaseConversionRequestedEvent(CaseConversionType.Lower));

    [RelayCommand]
    private void ToTitleCase() => _messenger.Send(new CaseConversionRequestedEvent(CaseConversionType.Title));

    [RelayCommand]
    private void ToSentenceCase() => _messenger.Send(new CaseConversionRequestedEvent(CaseConversionType.Sentence));

    [RelayCommand]
    private void ToggleCase() => _messenger.Send(new CaseConversionRequestedEvent(CaseConversionType.Toggle));

    [RelayCommand]
    private void ConvertFilePointer() => _messenger.Send(new ConvertFilePointerRequestedEvent());

    [RelayCommand]
    private void PowerPasteUp() => _messenger.Send(new PowerPasteUpRequestedEvent());

    [RelayCommand]
    private void PowerPasteDown() => _messenger.Send(new PowerPasteDownRequestedEvent());

    [RelayCommand]
    private void PowerPasteToggle() => _messenger.Send(new PowerPasteToggleRequestedEvent());

    // ==========================
    // Tools Menu Commands
    // ==========================

    [RelayCommand]
    private void AutoCapture()
    {
        _messenger.Send(new ToggleAutoCaptureEvent());
        // Note: IsAutoCapturing will be updated via StateRefreshRequestedEvent
    }

    [RelayCommand]
    private void Options() => _messenger.Send(new OpenOptionsDialogEvent());

    [RelayCommand]
    private void AppProfile() => _messenger.Send(new OpenOptionsDialogEvent("AppProfiles"));

    // ClipMate 7's Tools > Language opened its Font/Language page; ClipMate has no translations yet, so the Fonts tab
    [RelayCommand]
    private void Language() => _messenger.Send(new OpenOptionsDialogEvent("Fonts"));

    [RelayCommand]
    private void ClipboardDiagnostics()
    {
        var viewModel = _serviceProvider.GetRequiredService<ClipboardDiagnosticsViewModel>();
        var activeWindowService = _serviceProvider.GetRequiredService<IActiveWindowService>();
        var dialog = new ClipboardDiagnosticsDialog(viewModel)
        {
            Owner = activeWindowService.DialogOwner,
        };

        dialog.ShowDialog();
    }

    [RelayCommand]
    private void TracePaste()
    {
        var viewModel = _serviceProvider.GetRequiredService<PasteTraceViewModel>();
        var activeWindowService = _serviceProvider.GetRequiredService<IActiveWindowService>();
        var dialog = new PasteTraceDialog(viewModel)
        {
            Owner = activeWindowService.DialogOwner,
        };

        dialog.Show(); // Modeless
    }

    [RelayCommand]
    private async Task ReestablishClipboard()
    {
        try
        {
            // Stop and restart clipboard monitoring to re-register the listener
            var wasMonitoring = _clipboardService.IsMonitoring;

            if (wasMonitoring)
            {
                await _clipboardService.StopMonitoringAsync();
                await _clipboardService.StartMonitoringAsync();

                _messenger.Send(new StatusUpdateEvent("Clipboard connection re-established successfully"));
            }
            else
                _messenger.Send(new StatusUpdateEvent("Clipboard monitoring is not active"));
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Failed to re-establish clipboard connection: {ex.Message}",
                "Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Shows the SQL Maintenance window for the active database.
    /// Used when there's only one database loaded.
    /// </summary>
    [RelayCommand]
    private void ShowSqlWindow()
    {
        var collectionService = _serviceProvider.GetRequiredService<ICollectionService>();
        var databaseKey = collectionService.GetActiveDatabaseKey();
        if (string.IsNullOrEmpty(databaseKey))
            return;

        ShowSqlWindowForDatabase(databaseKey);
    }

    /// <summary>
    /// Shows the SQL Maintenance window for a specific database.
    /// Used from the dynamic submenu when multiple databases are loaded.
    /// </summary>
    /// <param name="databaseKey">The database key (file path) to open.</param>
    [RelayCommand]
    private void ShowSqlWindowForDatabase(string? databaseKey)
    {
        if (string.IsNullOrEmpty(databaseKey))
            return;

        var viewModel = _serviceProvider.GetRequiredService<SqlMaintenanceViewModel>();
        var configService = _serviceProvider.GetRequiredService<IConfigurationService>();
        var sqlMaintenanceFactory = _serviceProvider.GetRequiredService<SqlMaintenanceServiceFactory>();
        var logger = _serviceProvider.GetRequiredService<ILogger<SqlMaintenanceDialog>>();
        var activeWindowService = _serviceProvider.GetRequiredService<IActiveWindowService>();

        var sqlMaintenanceService = sqlMaintenanceFactory.Create(databaseKey);
        var dialog = new SqlMaintenanceDialog(viewModel, sqlMaintenanceService, configService, logger)
        {
            Owner = activeWindowService.DialogOwner,
        };

        dialog.ShowDialog();
    }

    [RelayCommand]
    private void ShowEventLog()
    {
        var viewModel = _serviceProvider.GetRequiredService<EventLogViewModel>();
        var activeWindowService = _serviceProvider.GetRequiredService<IActiveWindowService>();
        var dialog = new EventLogDialog(viewModel);
        dialog.CenterOnOwnerOrScreen(activeWindowService.DialogOwner);
        dialog.ShowDialog();
    }

    [RelayCommand]
    private void ManageTemplates() => _messenger.Send(new OpenTemplateEditorDialogEvent());

    [RelayCommand]
    private void TextTools() => _messenger.Send(new OpenTextToolsDialogEvent());

    // ==========================
    // View Menu Commands
    // ==========================

    [RelayCommand]
    private void Search() => _messenger.Send(new ShowSearchWindowEvent());

    [RelayCommand]
    private void SelectPrevious() => _messenger.Send(new SelectPreviousClipEvent());

    [RelayCommand]
    private void SelectNext() => _messenger.Send(new SelectNextClipEvent());

    [RelayCommand]
    private void SwitchToLastCollection() => _messenger.Send(new SwitchToLastCollectionRequestedEvent());

    [RelayCommand]
    private void SwitchToFavoriteCollection() => _messenger.Send(new SwitchToFavoriteCollectionRequestedEvent());

    [RelayCommand]
    private void SelectCollection()
    {
        if (SelectCollectionShowsMenu)
            _messenger.Send(new SelectCollectionRequestedEvent());
        else
            _messenger.Send(new SelectNextCollectionRequestedEvent());
    }

    [RelayCommand]
    private void OpenSourceUrl() => _messenger.Send(new OpenSourceUrlRequestedEvent());

    [RelayCommand]
    private void LaunchCharMap()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "charmap.exe",
                UseShellExecute = true,
            });
        }
        catch
        {
            // Silently fail if charmap is not available
        }
    }

    [RelayCommand]
    private void ViewClip() => _clipViewerWindowManager.ToggleVisibility();

    [RelayCommand]
    private void SwitchView()
    {
        // Determine which window type is currently active
        var explorerWindow = Application.Current.Windows.OfType<ExplorerWindow>().FirstOrDefault();
        var classicWindow = Application.Current.Windows.OfType<ClassicWindow>().FirstOrDefault();

        // If Explorer is visible, switch to Classic
        if (explorerWindow?.IsVisible == true)
        {
            explorerWindow.Close();
            if (classicWindow == null)
                _ = _serviceProvider.GetRequiredService<ClassicWindow>();

            _messenger.Send(new ShowClipBarRequestedEvent());
        }
        // If Classic is visible, switch to Explorer
        else if (classicWindow?.IsVisible == true)
        {
            classicWindow.Close();
            if (explorerWindow == null)
                _ = _serviceProvider.GetRequiredService<ExplorerWindow>();

            _messenger.Send(new ShowExplorerWindowEvent());
        }
        // If neither is visible, default to showing Explorer
        else
        {
            if (explorerWindow == null)
                _ = _serviceProvider.GetRequiredService<ExplorerWindow>();

            _messenger.Send(new ShowExplorerWindowEvent());
        }
    }

    [RelayCommand]
    private void OpenExplorer()
    {
        if (!Application.Current.Windows.OfType<ExplorerWindow>().Any())
            _ = _serviceProvider.GetRequiredService<ExplorerWindow>();

        _messenger.Send(new ShowExplorerWindowEvent());
    }

    [RelayCommand]
    private void OpenClassic()
    {
        if (!Application.Current.Windows.OfType<ClassicWindow>().Any())
            _ = _serviceProvider.GetRequiredService<ClassicWindow>();

        _messenger.Send(new ShowClipBarRequestedEvent());
    }

    [RelayCommand]
    private void CloseAllWindows()
    {
        // Close all windows except the main hidden window that hosts the tray icon
        var windowsToClose = Application.Current.Windows
            .Cast<Window>()
            .Where(p => p.IsVisible && p != Application.Current.MainWindow)
            .ToList();

        foreach (var window in windowsToClose)
            window.Close();
    }

    // ==========================
    // Help Menu Commands
    // ==========================

    [RelayCommand]
    private void About()
    {
        var viewModel = _serviceProvider.GetRequiredService<AboutDialogViewModel>();
        var activeWindowService = _serviceProvider.GetRequiredService<IActiveWindowService>();
        var dialog = new AboutDialog(viewModel);
        dialog.CenterOnOwnerOrScreen(activeWindowService.DialogOwner);
        dialog.ShowDialog();
    }

    [RelayCommand]
    private void Documentation()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "https://jeremy.browns.info/ClipMate/",
            UseShellExecute = true,
        });
    }

    [RelayCommand]
    private void ViewOnGitHub()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "https://github.com/tsabo/clipmate",
            UseShellExecute = true,
        });
    }

    // ==========================
    // Toolbar Commands
    // ==========================

    [RelayCommand]
    private void MoveToInbox() => _messenger.Send(new MoveToNamedCollectionRequestedEvent("Inbox"));

    [RelayCommand]
    private void MoveToSafe() => _messenger.Send(new MoveToNamedCollectionRequestedEvent("Safe"));

    [RelayCommand]
    private void MoveToOverflow() => _messenger.Send(new MoveToNamedCollectionRequestedEvent("Overflow"));

    [RelayCommand]
    private void MoveToSamples() => _messenger.Send(new MoveToNamedCollectionRequestedEvent("Samples"));

    [RelayCommand]
    private void MoveToTrash() => _messenger.Send(new MoveToNamedCollectionRequestedEvent("Trash"));

    [RelayCommand]
    private void SelectInbox() => _messenger.Send(new SelectNamedCollectionRequestedEvent("Inbox"));

    [RelayCommand]
    private void SelectSafe() => _messenger.Send(new SelectNamedCollectionRequestedEvent("Safe"));

    [RelayCommand]
    private void SelectOverflow() => _messenger.Send(new SelectNamedCollectionRequestedEvent("Overflow"));

    [RelayCommand]
    private void SelectSamples() => _messenger.Send(new SelectNamedCollectionRequestedEvent("Samples"));

    [RelayCommand]
    private void SelectTrash() => _messenger.Send(new SelectNamedCollectionRequestedEvent("Trash"));

    // ==========================
    // QuickPaste Menu Commands
    // ==========================

    [RelayCommand]
    private void SendTab() => _messenger.Send(new QuickPasteSendTabEvent());

    [RelayCommand]
    private void SendEnter() => _messenger.Send(new QuickPasteSendEnterEvent());

    [RelayCommand]
    private void PasteNow()
    {
        // Paste the currently selected clip immediately
        _messenger.Send(new QuickPasteNowEvent());
    }

    [RelayCommand]
    private void ResetSequence()
    {
        // Reset the template sequence counter
        var templateService = _serviceProvider.GetRequiredService<ITemplateService>();
        templateService.ResetSequenceCounter();
    }

    [RelayCommand]
    private void ToggleGoBack()
    {
        var current = _quickPasteService.GetGoBackState();
        _quickPasteService.SetGoBackState(!current);
        GoBackEnabled = !current;
    }

    [RelayCommand]
    private void ToggleTargetLock()
    {
        var isLocked = _pasteTarget.IsLocked;
        _pasteTargetTracker.SetLocked(!isLocked);
        IsTargetLocked = !isLocked;
    }

    [RelayCommand]
    private void QuickPasteSettings() => _messenger.Send(new OpenOptionsDialogEvent("QuickPaste"));

    // ==========================
    // Event Handlers
    // ==========================

    /// <summary>
    /// Handles PowerPaste state changes to update the icon.
    /// </summary>
    private void OnPowerPasteStateChanged(object? sender, PowerPasteStateChangedEventArgs e)
    {
        // Update icon based on state and direction
        PowerPasteIcon = e.NewState == PowerPasteState.Active
            ? e.Direction == PowerPasteDirection.Up
                ? Icons.PowerPasteUp
                : Icons.PowerPasteDown
            : Icons.PowerPaste; // Inactive state shows default icon
    }
}
