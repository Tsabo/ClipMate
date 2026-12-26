using System.Windows.Interop;
using System.Windows.Threading;
using ClipMate.Platform.Helpers;
using Application = System.Windows.Application;

namespace ClipMate.App.Services;

/// <summary>
/// Classic's two sizes, as in ClipMate 7: rolled up to a slim bar, or dropped down to show the clip list and a preview.
/// Unless it is tacked, it rolls up when another program gets focus.
/// </summary>
public sealed class ClassicDropDown
{
    /// <summary>
    /// How low the window can be made when it is dropped down, with one clip list.
    /// </summary>
    public const double DefaultMinimumHeight = 250;

    private readonly FrameworkElement _body;
    private readonly FrameworkElement _header;
    private readonly TimeProvider _timeProvider;
    private readonly Window _window;
    private double _borders;
    private DateTimeOffset _droppedAt = DateTimeOffset.MinValue;
    private double? _movedTo;
    private double _rolledTop;

    /// <summary>
    /// Creates the drop-down of a window that has loaded, dropped down.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="header">What stays when it is rolled up.</param>
    /// <param name="body">What drops down below it.</param>
    public ClassicDropDown(Window window, FrameworkElement header, FrameworkElement body, TimeProvider? timeProvider = null)
    {
        _window = window ?? throw new ArgumentNullException(nameof(window));
        _header = header ?? throw new ArgumentNullException(nameof(header));
        _body = body ?? throw new ArgumentNullException(nameof(body));
        _timeProvider = timeProvider ?? TimeProvider.System;

        _window.MinHeight = MinimumDroppedHeight;
        DroppedHeight = Math.Max(_window.Height, MinimumDroppedHeight);
        MeasureBorders();
        _header.SizeChanged += (_, _) => FitRolledUp();
        _window.Activated += (_, _) => HideBody();
    }

    /// <summary>
    /// Gets whether the list and the preview show.
    /// </summary>
    public bool IsDroppedDown { get; private set; } = true;

    /// <summary>
    /// Gets or sets how low the window can be made when it is dropped down. A window that is lower grows.
    /// </summary>
    public double MinimumDroppedHeight
    {
        get;
        set
        {
            field = value;
            DroppedHeight = Math.Max(DroppedHeight, value);
            if (IsDroppedDown)
                _window.MinHeight = value;
        }
    } = DefaultMinimumHeight;

    /// <summary>
    /// Gets how high the window is when it is dropped down.
    /// </summary>
    public double DroppedHeight { get; private set; }

    /// <summary>
    /// Gets where the top of the window is when it is rolled up, which is where the user put it.
    /// </summary>
    public double Top => _movedTo is { } movedTo && IsAt(movedTo) ? _rolledTop : _window.Top;

    /// <summary>
    /// Why the window stays dropped down when ClipMate loses focus, or null to roll it up.
    /// </summary>
    /// <param name="isTacked">The tack button is down.</param>
    /// <param name="goBack">QuickPaste's GoBack is on: ClipMate takes focus back after the paste.</param>
    /// <param name="sinceDropped">Time since it dropped down, because the hotkey itself changes the focus.</param>
    /// <param name="hasOpenDialog">One of ClipMate's dialogs is open.</param>
    /// <param name="isDragging">Clips are being dragged out of the list.</param>
    internal static string? StayDownReason(bool isTacked, bool goBack, TimeSpan sinceDropped, bool hasOpenDialog, bool isDragging)
    {
        if (isTacked)
            return "it is tacked";

        if (goBack)
            return "QuickPaste GoBack is on";

        if (sinceDropped < WindowVisibilityController.ShowGracePeriod)
            return $"dropped down {sinceDropped.TotalMilliseconds:F0} ms ago";

        if (hasOpenDialog)
            return "a dialog is open";

        return isDragging ? "clips are being dragged" : null;
    }

    /// <summary>
    /// Why the window stays dropped down now that ClipMate has lost focus, or null to roll it up.
    /// </summary>
    public string? StayDownReason(bool isTacked, bool goBack, bool isDragging)
    {
        if (_window.WindowState == WindowState.Maximized)
            return "it is maximized";

        var hasOpenDialog = ComponentDispatcher.IsThreadModal || _window.OwnedWindows.Cast<Window>().Any(p => p.IsVisible);
        return StayDownReason(isTacked, goBack, _timeProvider.GetUtcNow() - _droppedAt, hasOpenDialog, isDragging);
    }

    /// <summary>
    /// Whether another program has focus.
    /// </summary>
    public static bool IsClipMateInactive() => Application.Current?.Windows.Cast<Window>().Any(p => p.IsActive) == false;

    /// <summary>
    /// Drops the window down. One at the bottom of the screen moves up while it is down.
    /// </summary>
    public void DropDown()
    {
        _droppedAt = _timeProvider.GetUtcNow();
        if (IsDroppedDown)
            return;

        IsDroppedDown = true;
        _body.Visibility = Visibility.Visible;
        _window.MaxHeight = double.PositiveInfinity;
        _window.Height = DroppedHeight;
        _window.MinHeight = MinimumDroppedHeight;

        _rolledTop = _window.Top;
        _movedTo = null;
        if (GetWorkArea() is not { } workArea)
            return;

        var top = Math.Max(workArea.Top, Math.Min(_window.Top, workArea.Bottom - DroppedHeight));
        if (IsAt(top) || top > _window.Top)
            return;

        _window.Top = top;
        _movedTo = top;
    }

    /// <summary>
    /// Rolls the window up, unless it is maximized.
    /// </summary>
    /// <returns>Whether it is rolled up now.</returns>
    public bool RollUp()
    {
        if (!IsDroppedDown)
            return true;

        if (_window.WindowState == WindowState.Maximized)
            return false;

        DroppedHeight = _window.WindowState == WindowState.Normal ? _window.Height : _window.RestoreBounds.Height;
        MeasureBorders();
        IsDroppedDown = false;
        FitRolledUp();

        // Hiding the preview's editor makes its window active, which would take the focus from the program that just got
        // it. The window is too low to show it anyway, so that waits until the user is back.
        if (_window.IsActive)
            HideBody();

        var top = Top;
        _movedTo = null;
        _window.Top = top;
        return true;
    }

    /// <summary>
    /// Notes the height the user gave the window, before it is saved.
    /// </summary>
    public void KeepSize()
    {
        if (IsDroppedDown)
            DroppedHeight = _window.WindowState == WindowState.Normal ? _window.Height : _window.RestoreBounds.Height;
    }

    private void HideBody()
    {
        if (IsDroppedDown || _body.Visibility == Visibility.Collapsed)
            return;

        _body.Visibility = Visibility.Collapsed;

        // The list or the editor had the keyboard, and the Spacebar has to work in the bar too
        _window.Dispatcher.InvokeAsync(() =>
        {
            if (!IsDroppedDown && _window.IsActive)
                _window.Focus();
        }, DispatcherPriority.Input);
    }

    // The title bar and borders, while the window is certain to be higher than its content needs
    private void MeasureBorders()
    {
        if (_window.Content is FrameworkElement { ActualHeight: > 0 } content && _window.ActualHeight > content.ActualHeight)
            _borders = _window.ActualHeight - content.ActualHeight;
    }

    // A fixed height, so that only the width can be changed
    private void FitRolledUp()
    {
        if (IsDroppedDown)
            return;

        var height = Math.Ceiling(_borders + _header.ActualHeight);
        _window.MinHeight = 0;
        _window.MaxHeight = height;
        _window.Height = height;
        _window.MinHeight = height;
    }

    // In the window's own units, which depend on the monitor's scaling
    private (double Top, double Bottom)? GetWorkArea()
    {
        if (PresentationSource.FromVisual(_window) is not HwndSource { CompositionTarget: { } target } source ||
            MonitorInterop.GetWorkArea(source.Handle) is not { } workArea)
            return null;

        var scale = target.TransformFromDevice.M22;
        return (workArea.Top * scale, workArea.Bottom * scale);
    }

    private bool IsAt(double top) => Math.Abs(_window.Top - top) < 1;
}
