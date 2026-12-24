using System.Collections.ObjectModel;
using System.Windows.Input;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using ModifierKeys = System.Windows.Input.ModifierKeys;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for the ClipViewer toolbar providing text editing and transformation operations.
/// </summary>
public partial class ClipViewerToolbarViewModel : ObservableObject
{
    private readonly ILogger<ClipViewerToolbarViewModel> _logger;
    private readonly IMessenger _messenger;

    [ObservableProperty]
    private bool _isTacked;

    [ObservableProperty]
    private bool _isWordWrapEnabled;

    [ObservableProperty]
    private string _selectedLanguage = "plaintext";

    [ObservableProperty]
    private bool _showNonPrintingCharacters;

    public ClipViewerToolbarViewModel(IMessenger messenger, ILogger<ClipViewerToolbarViewModel> logger)
    {
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Available languages will be populated from Monaco Editor after initialization
        AvailableLanguages = [];
    }

    /// <summary>
    /// Gets the available programming languages for syntax highlighting.
    /// Populated dynamically from Monaco Editor's registered languages.
    /// </summary>
    public ObservableCollection<string> AvailableLanguages { get; }

    #region Help Command

    [RelayCommand]
    private void ShowHelp()
    {
        _logger.LogDebug("Help requested");
        OnShowHelpRequested?.Invoke();
    }

    #endregion

    partial void OnSelectedLanguageChanged(string value)
    {
        _logger.LogDebug("Language changed to: {Language}", value);
        OnLanguageChanged?.Invoke(value);
    }

    #region Action Handlers (set by ClipViewerControl)

    public Action? OnCutRequested { get; set; }

    public Action? OnCopyRequested { get; set; }

    public Action? OnPasteRequested { get; set; }

    public Action<string>? OnRemoveLineBreaksRequested { get; set; }

    public Action<string>? OnConvertCaseRequested { get; set; }

    public Action<TextEncodingOperation>? OnConvertEncodingRequested { get; set; }

    public Action? OnSetAsTitleRequested { get; set; }

    public Action? OnTrimRequested { get; set; }

    public Action? OnCheckSpellingRequested { get; set; }

    /// <summary>Shift Left or Right: true for right, and for left whether Ctrl was held (remove any first character).</summary>
    public Action<bool, bool>? OnShiftRequested { get; set; }

    public Action? OnOpenTextCleanupDialogRequested { get; set; }

    public Action? OnUndoRequested { get; set; }

    public Action? OnFindRequested { get; set; }

    public Action? OnShowHelpRequested { get; set; }

    public Action<string>? OnLanguageChanged { get; set; }

    #endregion

    #region View Commands

    [RelayCommand]
    private void ToggleTack()
    {
        IsTacked = !IsTacked;
        _logger.LogDebug("Tack toggled: {IsTacked}", IsTacked);
    }

    [RelayCommand]
    private void ToggleWordWrap()
    {
        IsWordWrapEnabled = !IsWordWrapEnabled;
        _logger.LogDebug("Word wrap toggled: {IsWordWrapEnabled}", IsWordWrapEnabled);
    }

    [RelayCommand]
    private void ToggleShowNonPrinting()
    {
        ShowNonPrintingCharacters = !ShowNonPrintingCharacters;
        _logger.LogDebug("Show non-printing characters toggled: {ShowNonPrintingCharacters}", ShowNonPrintingCharacters);
    }

    #endregion

    #region Clipboard Commands

    [RelayCommand]
    private void NewClip()
    {
        _logger.LogDebug("New clip requested");
        _messenger.Send(new CreateNewClipRequestedEvent(Guid.Empty));
    }

    [RelayCommand]
    private void Cut()
    {
        _logger.LogDebug("Cut requested");
        OnCutRequested?.Invoke();
    }

    [RelayCommand]
    private void Copy()
    {
        _logger.LogDebug("Copy requested");
        OnCopyRequested?.Invoke();
    }

    [RelayCommand]
    private void Paste()
    {
        _logger.LogDebug("Paste requested");
        OnPasteRequested?.Invoke();
    }

    #endregion

    #region Transform Commands

    [RelayCommand]
    private void RemoveLineBreaks(string mode)
    {
        _logger.LogDebug("Remove line breaks requested with mode: {Mode}", mode);
        OnRemoveLineBreaksRequested?.Invoke(mode);
    }

    [RelayCommand]
    private void ConvertCase(string caseType)
    {
        _logger.LogDebug("Convert case requested: {CaseType}", caseType);
        OnConvertCaseRequested?.Invoke(caseType);
    }

    [RelayCommand]
    private void ConvertEncoding(TextEncodingOperation operation)
    {
        _logger.LogDebug("Convert encoding requested: {Operation}", operation);
        OnConvertEncodingRequested?.Invoke(operation);
    }

    [RelayCommand]
    private void SetAsTitle()
    {
        _logger.LogDebug("Set as title requested");
        OnSetAsTitleRequested?.Invoke();
    }

    // Ctrl removes the first character of each line whatever it is, as in ClipMate 7
    [RelayCommand]
    private void ShiftLeft()
    {
        _logger.LogDebug("Shift left requested");
        OnShiftRequested?.Invoke(false, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
    }

    [RelayCommand]
    private void ShiftRight()
    {
        _logger.LogDebug("Shift right requested");
        OnShiftRequested?.Invoke(true, false);
    }

    [RelayCommand]
    private void CheckSpelling()
    {
        _logger.LogDebug("Check spelling requested");
        OnCheckSpellingRequested?.Invoke();
    }

    [RelayCommand]
    private void Trim()
    {
        _logger.LogDebug("Trim requested");
        OnTrimRequested?.Invoke();
    }

    [RelayCommand]
    private void OpenTextCleanupDialog()
    {
        _logger.LogDebug("Text Cleanup dialog requested");
        OnOpenTextCleanupDialogRequested?.Invoke();
    }

    #endregion

    #region Edit Commands

    [RelayCommand]
    private void Undo()
    {
        _logger.LogDebug("Undo requested");
        OnUndoRequested?.Invoke();
    }

    [RelayCommand]
    private void Find()
    {
        _logger.LogDebug("Find requested");
        OnFindRequested?.Invoke();
    }

    #endregion
}
