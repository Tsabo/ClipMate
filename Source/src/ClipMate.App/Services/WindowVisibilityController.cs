using System.Windows.Interop;
using ClipMate.App.Views.Dialogs;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Platform.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Application = System.Windows.Application;

namespace ClipMate.App.Services;

/// <summary>
/// One window's View > Visibility, as ClipMate 7 does it for Classic, Explorer and the floating editor: Always On Top
/// keeps the window over other programs (and turns it transparent while ClipMate doesn't have focus, if set), Normal
/// lets them cover it, and Auto-Hide hides it when ClipMate loses focus. The mode is also on the window's system menu.
/// </summary>
public sealed partial class WindowVisibilityController : ObservableObject
{
    // ClipMate 7 ignores losing focus this soon after a window is shown, so the hotkey's own focus change can't hide it
    internal static readonly TimeSpan ShowGracePeriod = TimeSpan.FromMilliseconds(500);

    // System menu command IDs; the low four bits stay clear because Windows uses them in WM_SYSCOMMAND
    private const uint _alwaysOnTopMenuId = 0x4150;
    private const uint _normalMenuId = 0x4160;
    private const uint _autoHideMenuId = 0x4170;
    private const uint _transparencyMenuId = 0x4180;
    private const int _wmSysCommand = 0x0112;
    private const int _wmInitMenuPopup = 0x0117;
    private const int _wmStyleChanging = 0x007C;
    private const int _gwlExStyle = -20;

    private readonly IConfigurationService _configurationService;
    private readonly ILogger<WindowVisibilityController> _logger;
    private readonly IQuickPasteService _quickPasteService;
    private readonly WindowVisibilityConfiguration _settings;
    private readonly TimeProvider _timeProvider;
    private readonly Window _window;
    private readonly string _windowName;
    private bool _isTransparent;
    private DateTimeOffset _shownAt = DateTimeOffset.MinValue;
    private HwndSource? _source;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowVisibilityController" /> class and starts following
    /// <paramref name="window" />.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="settings">Its saved visibility, changed in place and saved when the user changes it.</param>
    /// <param name="windowName">Its name in the Transparency dialog and the log, such as "ClipMate Classic".</param>
    public WindowVisibilityController(Window window,
        WindowVisibilityConfiguration settings,
        string windowName,
        IConfigurationService configurationService,
        IQuickPasteService quickPasteService,
        ILogger<WindowVisibilityController> logger,
        TimeProvider? timeProvider = null)
    {
        _window = window ?? throw new ArgumentNullException(nameof(window));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _windowName = windowName;
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _quickPasteService = quickPasteService ?? throw new ArgumentNullException(nameof(quickPasteService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? TimeProvider.System;

        _window.Topmost = _settings.Mode == WindowVisibility.AlwaysOnTop;
        _window.IsVisibleChanged += Window_IsVisibleChanged;
        _window.Closed += Window_Closed;

        if (new WindowInteropHelper(_window).Handle != IntPtr.Zero)
            AddSystemMenu();
        else
            _window.SourceInitialized += Window_SourceInitialized;

        if (Application.Current is { } application)
        {
            application.Activated += Application_Activated;
            application.Deactivated += Application_Deactivated;
        }
    }

    /// <summary>
    /// Gets what the window does when ClipMate loses focus.
    /// </summary>
    public WindowVisibility Mode => _settings.Mode;

    /// <summary>
    /// Gets whether the window is Always On Top, for the menu's check mark.
    /// </summary>
    public bool IsAlwaysOnTop => _settings.Mode == WindowVisibility.AlwaysOnTop;

    /// <summary>
    /// Gets whether the window is Normal, for the menu's check mark.
    /// </summary>
    public bool IsNormal => _settings.Mode == WindowVisibility.Normal;

    /// <summary>
    /// Gets whether the window is Auto-Hide, for the menu's check mark.
    /// </summary>
    public bool IsAutoHide => _settings.Mode == WindowVisibility.AutoHide;

    /// <summary>
    /// Why an Auto-Hide window stays up when ClipMate loses focus, or null to hide it.
    /// </summary>
    /// <param name="goBack">QuickPaste's GoBack is on: ClipMate takes focus back after the paste (ClipMate 7).</param>
    /// <param name="sinceShown">Time since the window was shown (ClipMate 7 waits 500 ms).</param>
    /// <param name="hasOpenDialog">A dialog the window owns is open; hiding the window would leave it stranded.</param>
    internal static string? AutoHideSkipReason(bool goBack, TimeSpan sinceShown, bool hasOpenDialog)
    {
        if (goBack)
            return "QuickPaste GoBack is on";

        if (sinceShown < ShowGracePeriod)
            return $"shown {sinceShown.TotalMilliseconds:F0} ms ago";

        return hasOpenDialog ? "one of its dialogs is open" : null;
    }

    [RelayCommand]
    private void SetAlwaysOnTop() => SetMode(WindowVisibility.AlwaysOnTop);

    [RelayCommand]
    private void SetNormal() => SetMode(WindowVisibility.Normal);

    [RelayCommand]
    private void SetAutoHide() => SetMode(WindowVisibility.AutoHide);

    [RelayCommand]
    private void Transparency()
    {
        var dialog = new TransparencyDialog(_windowName, _settings.Alpha) { Owner = _window };
        if (dialog.ShowDialog() != true)
            return;

        _settings.Alpha = dialog.Alpha;
        _logger.LogInformation("{Window} transparency set to alpha {Alpha}", _windowName, _settings.Alpha);
        _ = _configurationService.SaveAsync();
    }

    private void SetMode(WindowVisibility mode)
    {
        if (_settings.Mode == mode)
            return;

        _settings.Mode = mode;
        _window.Topmost = mode == WindowVisibility.AlwaysOnTop;
        if (mode != WindowVisibility.AlwaysOnTop)
            MakeOpaque();

        _logger.LogInformation("{Window} visibility set to {Mode}", _windowName, mode);
        OnPropertyChanged(nameof(Mode));
        OnPropertyChanged(nameof(IsAlwaysOnTop));
        OnPropertyChanged(nameof(IsNormal));
        OnPropertyChanged(nameof(IsAutoHide));
        _ = _configurationService.SaveAsync();
    }

    private void Application_Deactivated(object? sender, EventArgs e)
    {
        if (!_window.IsVisible || _window.WindowState == WindowState.Minimized)
            return;

        if (_settings.UnfocusedAlpha is { } alpha)
            MakeTransparent(alpha);

        if (_settings.Mode != WindowVisibility.AutoHide)
            return;

        var hasOpenDialog = _window.OwnedWindows.Cast<Window>().Any(p => p.IsVisible);
        var reason = AutoHideSkipReason(_quickPasteService.GetGoBackState(), _timeProvider.GetUtcNow() - _shownAt, hasOpenDialog);
        if (reason != null)
        {
            _logger.LogDebug("{Window} is Auto-Hide but stays up when ClipMate loses focus: {Reason}", _windowName, reason);

            return;
        }

        _logger.LogDebug("{Window} hidden: Auto-Hide and ClipMate lost focus", _windowName);
        _window.Hide();
    }

    private void Application_Activated(object? sender, EventArgs e) => MakeOpaque();

    private void Window_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_window.IsVisible)
            _shownAt = _timeProvider.GetUtcNow();
        else
            MakeOpaque();
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        _window.SourceInitialized -= Window_SourceInitialized;
        AddSystemMenu();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _window.IsVisibleChanged -= Window_IsVisibleChanged;
        _window.Closed -= Window_Closed;
        _window.SourceInitialized -= Window_SourceInitialized;
        _source?.RemoveHook(WndProc);
        _source = null;

        if (Application.Current is { } application)
        {
            application.Activated -= Application_Activated;
            application.Deactivated -= Application_Deactivated;
        }
    }

    // Transparency as ClipMate 7's AlphaBlend: a layered window while ClipMate doesn't have focus, a plain one otherwise
    private void MakeTransparent(int alpha)
    {
        var hwnd = new WindowInteropHelper(_window).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        // Set first: the style change it makes comes back through WndProc, which keeps it while this is set
        _isTransparent = true;
        if (WindowVisibilityInterop.SetAlpha(hwnd, (byte)alpha))
            return;

        _isTransparent = false;
        _ = WindowVisibilityInterop.SetAlpha(hwnd, null);
        _logger.LogWarning("{Window} could not be made transparent", _windowName);
    }

    private void MakeOpaque()
    {
        if (!_isTransparent)
            return;

        _isTransparent = false;
        var hwnd = new WindowInteropHelper(_window).Handle;
        if (hwnd != IntPtr.Zero)
            _ = WindowVisibilityInterop.SetAlpha(hwnd, null);
    }

    // ClipMate 7 puts On Top, Normal, Auto-Hide and Transparency on each window's system menu too
    private void AddSystemMenu()
    {
        var hwnd = new WindowInteropHelper(_window).Handle;
        if (!WindowVisibilityInterop.AppendSystemMenuItems(hwnd,
            [
                (_alwaysOnTopMenuId, "Always On Top"),
                (_normalMenuId, "Normal Window"),
                (_autoHideMenuId, "Auto Hide"),
                (_transparencyMenuId, "Transparency..."),
            ]))
        {
            _logger.LogDebug("{Window} has no system menu; visibility is on the View menu only", _windowName);

            return;
        }

        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case _wmStyleChanging when wParam == _gwlExStyle && _isTransparent:
                WindowVisibilityInterop.KeepLayeredStyle(lParam);
                handled = true;
                break;

            case _wmInitMenuPopup:
                WindowVisibilityInterop.CheckSystemMenuItem(hwnd, _alwaysOnTopMenuId, IsAlwaysOnTop);
                WindowVisibilityInterop.CheckSystemMenuItem(hwnd, _normalMenuId, IsNormal);
                WindowVisibilityInterop.CheckSystemMenuItem(hwnd, _autoHideMenuId, IsAutoHide);
                break;

            case _wmSysCommand:
                handled = RunSystemMenuCommand((uint)(wParam.ToInt64() & 0xFFF0));
                break;
        }

        return IntPtr.Zero;
    }

    private bool RunSystemMenuCommand(uint command)
    {
        switch (command)
        {
            case _alwaysOnTopMenuId:
                SetMode(WindowVisibility.AlwaysOnTop);
                return true;

            case _normalMenuId:
                SetMode(WindowVisibility.Normal);
                return true;

            case _autoHideMenuId:
                SetMode(WindowVisibility.AutoHide);
                return true;

            case _transparencyMenuId:
                // After the system menu closes, so the dialog isn't opened inside its message loop
                _window.Dispatcher.BeginInvoke(Transparency);
                return true;

            default:
                return false;
        }
    }
}
