using System.Collections.ObjectModel;
using ClipMate.Core.Events;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Platform.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for the QuickPaste toolbar.
/// </summary>
public partial class QuickPasteToolbarViewModel : ObservableObject, IRecipient<StateRefreshRequestedEvent>, IRecipient<ShortcutModeStatusMessage>, IDisposable
{
    private readonly IConfigurationService _configurationService;
    private readonly ILogger<QuickPasteToolbarViewModel> _logger;
    private readonly IMessenger _messenger;
    private readonly IPasteTarget _pasteTarget;
    private readonly IPasteTargetTracker _pasteTargetTracker;
    private readonly IQuickPasteService _quickPasteService;

    [ObservableProperty]
    private string _currentTargetDisplay = "No target";

    [ObservableProperty]
    private string _currentTargetString = string.Empty;

    [ObservableProperty]
    private string _currentTargetTooltip = "No active window detected";

    private bool _disposed;

    [ObservableProperty]
    private ObservableCollection<QuickPasteFormattingString> _formattingStrings = [];

    [ObservableProperty]
    private bool _goBackEnabled;

    [ObservableProperty]
    private bool _hasTarget;

    [ObservableProperty]
    private bool _isShortcutModeActive;

    [ObservableProperty]
    private bool _isTargetLocked;

    [ObservableProperty]
    private QuickPasteFormattingString? _selectedFormattingString;

    [ObservableProperty]
    private string _shortcutFilterText = string.Empty;

    [ObservableProperty]
    private string _targetLockIcon = "🔓";

    public QuickPasteToolbarViewModel(IQuickPasteService quickPasteService,
        IPasteTarget pasteTarget,
        IPasteTargetTracker pasteTargetTracker,
        IConfigurationService configurationService,
        IMessenger messenger,
        ILogger<QuickPasteToolbarViewModel> logger)
    {
        _quickPasteService = quickPasteService ?? throw new ArgumentNullException(nameof(quickPasteService));
        _pasteTarget = pasteTarget ?? throw new ArgumentNullException(nameof(pasteTarget));
        _pasteTargetTracker = pasteTargetTracker ?? throw new ArgumentNullException(nameof(pasteTargetTracker));
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Subscribe to target change events (sent from the foreground window monitor's thread)
        _messenger.Register<QuickPasteTargetChangedEvent>(this, (_, _) => OnTargetChanged());
        _messenger.Register<StateRefreshRequestedEvent>(this);

        // The formatting string can also be picked from Edit > QuickPaste > Select Formatting String, and the list
        // changes with the QuickPaste settings
        _messenger.Register<QuickPasteFormattingStringSelectedEvent>(this, (_, message) => UiThread.Run(() => OnFormattingStringSelected(message.FormattingString)));

        LoadFormattingStrings();
        UpdateTargetDisplay();
        UpdateGoBackState();
    }

    /// <summary>
    /// Disposes the view model and unregisters from messenger.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _messenger.UnregisterAll(this);
        _disposed = true;
    }

    /// <summary>
    /// Receives ShortcutModeStatusMessage to display shortcut filter on toolbar.
    /// </summary>
    public void Receive(ShortcutModeStatusMessage message)
    {
        IsShortcutModeActive = message.IsActive;
        ShortcutFilterText = message.IsActive
            ? message.Filter
            : string.Empty;
    }

    /// <summary>
    /// Receives a notification when service state changes and refreshes derived properties.
    /// </summary>
    /// <param name="message">The state refresh request event.</param>
    public void Receive(StateRefreshRequestedEvent message)
    {
        // Refresh state from services
        IsTargetLocked = _pasteTarget.IsLocked;
        GoBackEnabled = _quickPasteService.GetGoBackState();
    }

    /// <summary>
    /// Shows a formatting string picked elsewhere, reloading the list if the QuickPaste settings changed it. A pick made
    /// in the toolbar's own dropdown is already shown, so the list is left alone.
    /// </summary>
    private void OnFormattingStringSelected(QuickPasteFormattingString? format)
    {
        var configured = _configurationService.Configuration.Preferences.QuickPasteFormattingStrings;
        if (!FormattingStrings.SequenceEqual(configured))
        {
            LoadFormattingStrings();
            return;
        }

        if (format == null || ReferenceEquals(format, SelectedFormattingString))
            return;

        // DevExpress ComboBox needs the selected item to be one of its items
        SelectedFormattingString = FormattingStrings.FirstOrDefault(p => ReferenceEquals(p, format))
                                   ?? FormattingStrings.FirstOrDefault(p => p.Title == format.Title);
    }

    /// <summary>
    /// Loads formatting strings from configuration.
    /// </summary>
    private void LoadFormattingStrings()
    {
        var config = _configurationService.Configuration.Preferences;

        // Clear and reload instead of replacing the collection
        // This ensures proper binding updates with DevExpress controls
        FormattingStrings.Clear();
        foreach (var item in config.QuickPasteFormattingStrings)
            FormattingStrings.Add(item);

        // Get the selected formatting string from the service
        var serviceSelected = _quickPasteService.GetSelectedFormattingString();

        // Find the matching item in the FormattingStrings collection
        // DevExpress ComboBox requires the selected item to be from the ItemsSource collection
        if (serviceSelected != null)
        {
            SelectedFormattingString = FormattingStrings
                .FirstOrDefault(p => p.Title == serviceSelected.Title) ?? FormattingStrings.FirstOrDefault();
        }
        else if (FormattingStrings.Count > 0)
        {
            // Fallback to first item if service has no selection
            SelectedFormattingString = FormattingStrings[0];
        }
    }

    private void OnTargetChanged() => UiThread.Run(UpdateTargetDisplay);

    /// <summary>
    /// Updates the target display from the QuickPaste service.
    /// </summary>
    public void UpdateTargetDisplay()
    {
        var target = _pasteTarget.Window;
        if (target != null)
        {
            HasTarget = true;
            CurrentTargetString = target.TargetString;

            // Display process name with window title
            var displayText = !string.IsNullOrWhiteSpace(target.WindowTitle)
                ? $"{target.ProcessName} - {target.WindowTitle}"
                : target.ProcessName;

            CurrentTargetDisplay = displayText;
            CurrentTargetTooltip = $"Process: {target.ProcessName}\nClass: {target.ClassName}\nTitle: {target.WindowTitle}";
        }
        else
        {
            HasTarget = false;
            CurrentTargetString = string.Empty;
            CurrentTargetDisplay = "No target";
            CurrentTargetTooltip = "No active window detected";
        }

        IsTargetLocked = _pasteTarget.IsLocked;
        TargetLockIcon = IsTargetLocked
            ? "🔒"
            : "🔓";
    }

    /// <summary>
    /// Updates the GoBack enabled state from the QuickPaste service.
    /// </summary>
    public void UpdateGoBackState() => GoBackEnabled = _quickPasteService.GetGoBackState();

    /// <summary>
    /// Toggles the target lock state.
    /// </summary>
    [RelayCommand]
    private void ToggleTargetLock()
    {
        var isLocked = _pasteTarget.IsLocked;
        _pasteTargetTracker.SetLocked(!isLocked);
        IsTargetLocked = !isLocked;
        TargetLockIcon = !isLocked
            ? "🔒"
            : "🔓";

        _logger.LogDebug("Target lock toggled to {State}", !isLocked);
    }

    /// <summary>
    /// Pastes the currently selected clip immediately (triggered by clicking target text).
    /// </summary>
    [RelayCommand]
    private void PasteNow()
    {
        _logger.LogDebug("PasteNow triggered from toolbar, sending QuickPasteNowEvent");
        _messenger.Send(new QuickPasteNowEvent());
    }

    /// <summary>
    /// Sends a TAB keystroke to the target application.
    /// </summary>
    [RelayCommand]
    private async Task SendTab()
    {
        try
        {
            await _quickPasteService.SendTabKeystroke();
            _logger.LogDebug("TAB keystroke sent");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send TAB keystroke");
        }
    }

    /// <summary>
    /// Sends an ENTER keystroke to the target application.
    /// </summary>
    [RelayCommand]
    private async Task SendEnter()
    {
        try
        {
            await _quickPasteService.SendEnterKeystroke();
            _logger.LogDebug("ENTER keystroke sent");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send ENTER keystroke");
        }
    }

    /// <summary>
    /// Toggles the GoBack state.
    /// </summary>
    [RelayCommand]
    private void ToggleGoBack()
    {
        var current = _quickPasteService.GetGoBackState();
        _quickPasteService.SetGoBackState(!current);
        GoBackEnabled = !current;
        _logger.LogDebug("GoBack toggled to {State}", !current);
    }

    partial void OnSelectedFormattingStringChanged(QuickPasteFormattingString? value)
    {
        if (value == null)
            return;

        _quickPasteService.SelectFormattingString(value);
        _logger.LogDebug("Selected formatting string: {Title}", value.Title);
    }

    /// <summary>
    /// Adds the current target to the good target list.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasTarget))]
    private async Task AddToGoodTargets()
    {
        var config = _configurationService.Configuration.Preferences;
        if (!string.IsNullOrEmpty(CurrentTargetString) && !config.QuickPasteGoodTargets.Contains(CurrentTargetString))
        {
            // Replaced, not changed in place: the Paste Target tracker reads the list on another thread
            config.QuickPasteGoodTargets = [.. config.QuickPasteGoodTargets, CurrentTargetString];
            await _configurationService.SaveAsync();
            _logger.LogInformation("Added {Target} to good targets", CurrentTargetString);
        }
    }

    /// <summary>
    /// Adds the current target to the bad target list.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasTarget))]
    private async Task AddToBadTargets()
    {
        var config = _configurationService.Configuration.Preferences;
        if (!string.IsNullOrEmpty(CurrentTargetString) && !config.QuickPasteBadTargets.Contains(CurrentTargetString))
        {
            // Replaced, not changed in place: the Paste Target tracker reads the list on another thread
            config.QuickPasteBadTargets = [.. config.QuickPasteBadTargets, CurrentTargetString];
            await _configurationService.SaveAsync();
            _logger.LogInformation("Added {Target} to bad targets", CurrentTargetString);
        }
    }

    /// <summary>
    /// Opens the Options dialog to the QuickPaste settings tab.
    /// </summary>
    [RelayCommand]
    private void OpenQuickPasteSettings()
    {
        _logger.LogDebug("Opening QuickPaste settings");
        // Send message to open options dialog with QuickPaste tab selected
        _messenger.Send(new OpenOptionsDialogEvent("QuickPaste"));
    }
}
