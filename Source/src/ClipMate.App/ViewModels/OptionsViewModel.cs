using System.Diagnostics;
using ClipMate.Core.Events;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.ViewModels;

/// <summary>
/// Coordinator ViewModel for the Options dialog.
/// Delegates to child ViewModels for each tab.
/// </summary>
public partial class OptionsViewModel : ObservableObject
{
    private readonly IConfigurationService _configurationService;
    private readonly ILogger<OptionsViewModel> _logger;
    private readonly IMessenger _messenger;

    [ObservableProperty]
    private int _selectedTabIndex;

    public OptionsViewModel(IConfigurationService configurationService,
        IMessenger messenger,
        ILogger<OptionsViewModel> logger,
        GeneralOptionsViewModel generalOptionsViewModel,
        AppearanceOptionsViewModel appearanceOptionsViewModel,
        PowerPasteOptionsViewModel powerPasteOptionsViewModel,
        QuickPasteOptionsViewModel quickPasteOptionsViewModel,
        EditorOptionsViewModel editorOptionsViewModel,
        CapturingOptionsViewModel capturingOptionsViewModel,
        ApplicationProfilesOptionsViewModel applicationProfilesOptionsViewModel,
        SoundsOptionsViewModel soundsOptionsViewModel,
        HotkeysOptionsViewModel hotkeysOptionsViewModel,
        DatabaseOptionsViewModel databaseOptionsViewModel,
        AdvancedOptionsViewModel advancedOptionsViewModel,
        EncryptionOptionsViewModel encryptionOptionsViewModel,
        PrintOptionsViewModel printOptionsViewModel,
        DevicesOptionsViewModel devicesOptionsViewModel,
        FontsOptionsViewModel fontsOptionsViewModel)
    {
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        General = generalOptionsViewModel ?? throw new ArgumentNullException(nameof(generalOptionsViewModel));
        Appearance = appearanceOptionsViewModel ?? throw new ArgumentNullException(nameof(appearanceOptionsViewModel));
        PowerPaste = powerPasteOptionsViewModel ?? throw new ArgumentNullException(nameof(powerPasteOptionsViewModel));
        QuickPaste = quickPasteOptionsViewModel ?? throw new ArgumentNullException(nameof(quickPasteOptionsViewModel));
        Editor = editorOptionsViewModel ?? throw new ArgumentNullException(nameof(editorOptionsViewModel));
        Capturing = capturingOptionsViewModel ?? throw new ArgumentNullException(nameof(capturingOptionsViewModel));
        ApplicationProfiles = applicationProfilesOptionsViewModel ?? throw new ArgumentNullException(nameof(applicationProfilesOptionsViewModel));
        Sounds = soundsOptionsViewModel ?? throw new ArgumentNullException(nameof(soundsOptionsViewModel));
        Hotkeys = hotkeysOptionsViewModel ?? throw new ArgumentNullException(nameof(hotkeysOptionsViewModel));
        Database = databaseOptionsViewModel ?? throw new ArgumentNullException(nameof(databaseOptionsViewModel));
        Advanced = advancedOptionsViewModel ?? throw new ArgumentNullException(nameof(advancedOptionsViewModel));
        Encryption = encryptionOptionsViewModel ?? throw new ArgumentNullException(nameof(encryptionOptionsViewModel));
        Print = printOptionsViewModel ?? throw new ArgumentNullException(nameof(printOptionsViewModel));
        Devices = devicesOptionsViewModel ?? throw new ArgumentNullException(nameof(devicesOptionsViewModel));
        Fonts = fontsOptionsViewModel ?? throw new ArgumentNullException(nameof(fontsOptionsViewModel));

        // OK saves what each tab holds, which would undo these two resets
        Advanced.ApplicationProfilesCleared += (_, _) => ApplicationProfiles.ApplicationProfileNodes.Clear();
        Advanced.StartWithWindowsTurnedOff += (_, _) => General.StartWithWindows = false;

        // Note: LoadConfigurationAsync() will be called from the View's Loaded event
    }

    // Child ViewModels for each tab
    public GeneralOptionsViewModel General { get; }
    public AppearanceOptionsViewModel Appearance { get; }
    public PowerPasteOptionsViewModel PowerPaste { get; }
    public QuickPasteOptionsViewModel QuickPaste { get; }
    public EditorOptionsViewModel Editor { get; }
    public CapturingOptionsViewModel Capturing { get; }
    public ApplicationProfilesOptionsViewModel ApplicationProfiles { get; }
    public SoundsOptionsViewModel Sounds { get; }
    public HotkeysOptionsViewModel Hotkeys { get; }
    public DatabaseOptionsViewModel Database { get; }
    public AdvancedOptionsViewModel Advanced { get; }
    public EncryptionOptionsViewModel Encryption { get; }
    public PrintOptionsViewModel Print { get; }
    public DevicesOptionsViewModel Devices { get; }
    public FontsOptionsViewModel Fonts { get; }

    /// <summary>
    /// Selects a tab by name.
    /// </summary>
    /// <param name="tabName">Name of the tab to select (General, Pasting, QuickPaste, etc.)</param>
    public void SelectTab(string? tabName)
    {
        if (string.IsNullOrEmpty(tabName))
            return;

        SelectedTabIndex = tabName.ToUpperInvariant() switch
        {
            "GENERAL" => 0,
            "APPEARANCE" => 1,
            "PASTING" => 2,
            "QUICKPASTE" => 3,
            "EDITOR" => 4,
            "CAPTURING" => 5,
            "APPPROFILES" => 6,
            "FONTS" or "FONTLANGUAGE" => 7,
            "SOUNDS" => 8,
            "HOTKEYS" => 9,
            "DATABASE" => 10,
            "ADVANCED" => 11,
            "ENCRYPTION" => 12,
            "PRINT" => 13,
            "DEVICES" => 14,
            var _ => SelectedTabIndex,
        };

        _logger.LogDebug("Selected tab: {TabName} (index: {Index})", tabName, SelectedTabIndex);
    }

    /// <summary>
    /// Loads configuration from all child ViewModels.
    /// </summary>
    public async Task LoadConfigurationAsync()
    {
        await General.LoadAsync();
        Appearance.LoadAsync();
        PowerPaste.LoadAsync();
        QuickPaste.LoadAsync();
        Editor.LoadAsync();
        Capturing.LoadAsync();
        await ApplicationProfiles.LoadAsync();
        Fonts.LoadAsync();
        Sounds.LoadAsync();
        await Hotkeys.LoadConfigurationAsync();
        await Database.LoadAsync();
        Advanced.LoadAsync();
        Encryption.LoadFromConfiguration(_configurationService.Configuration.Encryption);
        Print.LoadAsync();
        await Devices.LoadAsync();

        _logger.LogDebug("Configuration loaded into all child ViewModels");
    }

    /// <summary>
    /// Saves the configuration from all child ViewModels.
    /// </summary>
    [RelayCommand]
    private async Task OkAsync()
    {
        try
        {
            // Save from all child ViewModels
            await General.SaveAsync();
            Appearance.SaveAsync();
            PowerPaste.SaveAsync();
            QuickPaste.SaveAsync();
            Editor.SaveAsync();
            Capturing.SaveAsync();
            await ApplicationProfiles.SaveAsync();
            Fonts.SaveAsync();
            Sounds.SaveAsync();
            await Hotkeys.SaveConfigurationAsync();
            await Database.SaveAsync();
            Advanced.SaveAsync();
            Encryption.SaveToConfiguration(_configurationService.Configuration.Encryption);
            Print.SaveAsync();
            Devices.Save();

            // If the Monaco editor theme follows the app theme, override whatever the Editor
            // tab saved with the theme matching the newly saved app theme.
            var appearanceConfig = _configurationService.Configuration.Appearance;
            if (appearanceConfig.MonacoThemeFollowsAppTheme)
            {
                _configurationService.Configuration.MonacoEditor.Theme = appearanceConfig.AppTheme == AppTheme.Dark
                    ? "vs-dark"
                    : "vs-light";
            }

            // Save to disk
            await _configurationService.SaveAsync();

            // Apply the DevExpress application theme
            App.ApplyApplicationTheme(appearanceConfig.AppTheme);

            // Broadcast preferences changed event
            _messenger.Send(new PreferencesChangedEvent());

            _logger.LogInformation("Configuration saved successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving configuration");
            throw;
        }
    }

    /// <summary>
    /// Cancels changes and reverts to saved configuration.
    /// </summary>
    [RelayCommand]
    private async Task CancelAsync()
    {
        // Reload configuration to discard changes
        await LoadConfigurationAsync();
        _logger.LogDebug("Configuration changes cancelled");
    }

    /// <summary>
    /// Shows help for the Options dialog.
    /// </summary>
    [RelayCommand]
    private void Help()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "https://jeremy.browns.info/ClipMate/options/",
            UseShellExecute = true,
        });

        _logger.LogInformation("Opening Options documentation");
    }
}
