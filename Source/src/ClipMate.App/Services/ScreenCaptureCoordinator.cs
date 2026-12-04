using System.IO;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using ClipMate.App.Views;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Platform.Helpers;
using ClipMate.Platform.ScreenCapture;
using ClipMate.Platform.Services;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using Windows.Win32;
using Application = System.Windows.Application;

namespace ClipMate.App.Services;

/// <summary>
/// Screen capture, as ClipMate 7 does it (<c>act_ScrnCap*Execute</c> and <c>ASGScreenCapture1Capture</c>): hide
/// ClipMate's windows, take the picture (for Area and Object, from a frozen picture of the screen the user picks on),
/// show the windows again, put the picture on the clipboard and save it as a clip with only its image, whatever the
/// Application Profiles say. Optionally prints it ("Automatically print screen shots?").
/// </summary>
public sealed class ScreenCaptureCoordinator : IRecipient<ScreenCaptureRequestedEvent>, IRecipient<ClipAddedEvent>
{
    private const string _pngFormat = "PNG";

    // Long enough for Windows to finish hiding ClipMate's windows (their fade-out) before the picture is taken
    private static readonly TimeSpan _hideDelay = TimeSpan.FromMilliseconds(250);

    private readonly IClipboardService _clipboardService;
    private readonly IClipPrinter _clipPrinter;
    private readonly IConfigurationService _configurationService;
    private readonly ICurrentClipWriter _currentClipWriter;
    private readonly IScreenGrabber _grabber;
    private readonly ILogger<ScreenCaptureCoordinator> _logger;
    private readonly IMessenger _messenger;
    private readonly HashSet<Guid> _screenshotsToPrint = [];
    private readonly Lock _screenshotsToPrintLock = new();
    private readonly TimeProvider _timeProvider;
    private bool _capturing;

    public ScreenCaptureCoordinator(IScreenGrabber grabber,
        IClipboardService clipboardService,
        IConfigurationService configurationService,
        ICurrentClipWriter currentClipWriter,
        IClipPrinter clipPrinter,
        IMessenger messenger,
        ILogger<ScreenCaptureCoordinator> logger,
        TimeProvider? timeProvider = null)
    {
        _grabber = grabber ?? throw new ArgumentNullException(nameof(grabber));
        _clipboardService = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _currentClipWriter = currentClipWriter ?? throw new ArgumentNullException(nameof(currentClipWriter));
        _clipPrinter = clipPrinter ?? throw new ArgumentNullException(nameof(clipPrinter));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? TimeProvider.System;

        _messenger.Register<ScreenCaptureRequestedEvent>(this);
        _messenger.Register<ClipAddedEvent>(this);
    }

    /// <summary>
    /// Prints a captured screen shot when "Automatically print screen shots?" is on: ClipMate's own screen captures,
    /// and, as ClipMate 7 does in <c>CaptureTheClip</c>, a picture from no program (the PrintScreen key).
    /// </summary>
    public async void Receive(ClipAddedEvent message)
    {
        bool ownScreenshot;
        lock (_screenshotsToPrintLock)
            ownScreenshot = _screenshotsToPrint.Remove(message.Clip.Id);

        if (!message.Captured || !_configurationService.Configuration.Print.PrintScreenshotsAutomatically)
            return;

        var printScreen = message.Clip.SourceApplicationName == ClipboardService.NoOwnerApplication && message.Clip.ImageData is { Length: > 0 };
        if (!ownScreenshot && !printScreen)
            return;

        try
        {
            Task? printing = null;
            await UiThread.RunAsync(() => printing = _clipPrinter.PrintAsync([message.Clip.Id], message.DatabaseKey));
            if (printing != null)
                await printing;

            _logger.LogInformation("Printed screen shot {ClipId}", message.Clip.Id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not print screen shot {ClipId}", message.Clip.Id);
        }
    }

    /// <summary>
    /// Runs a screen capture command or hotkey. Sent on the UI thread, as menus and hotkeys are.
    /// </summary>
    public async void Receive(ScreenCaptureRequestedEvent message)
    {
        try
        {
            await CaptureAsync(message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Screen capture {Kind} failed", message.Kind);
        }
    }

    private async Task CaptureAsync(ScreenCaptureRequestedEvent request)
    {
        if (_capturing)
        {
            _logger.LogDebug("Screen capture {Kind} ignored: a screen capture is already running", request.Kind);

            return;
        }

        _capturing = true;
        BitmapSource? picture;
        var hidden = new List<Window>();
        try
        {
            // The current screen is the one ClipMate is on, so it is found before ClipMate hides
            var anchor = FindAnchorWindow();
            hidden = HideClipMateWindows();
            if (hidden.Count > 0)
                await Task.Delay(_hideDelay, _timeProvider);

            picture = await TakePictureAsync(request, anchor);
        }
        finally
        {
            foreach (var window in hidden)
                window.Show();

            _capturing = false;
        }

        if (picture == null)
            return;

        await SaveAsync(picture, request.Kind);
    }

    private async Task<BitmapSource?> TakePictureAsync(ScreenCaptureRequestedEvent request, nint anchor)
    {
        switch (request.Kind)
        {
            case ScreenCaptureKind.Desktop:
                return _grabber.Capture(_grabber.GetVirtualScreenBounds());

            case ScreenCaptureKind.CurrentScreen:
            case ScreenCaptureKind.CurrentScreenWithCursor:
            {
                var monitor = _grabber.GetMonitorOfWindow(anchor) ?? _grabber.GetMonitors().FirstOrDefault(p => p.IsPrimary);
                if (monitor == null)
                {
                    _logger.LogDebug("Screen capture {Kind} skipped: no monitor found", request.Kind);

                    return null;
                }

                return _grabber.Capture(monitor.PhysicalBounds, request.Kind == ScreenCaptureKind.CurrentScreenWithCursor);
            }

            case ScreenCaptureKind.Monitor:
            {
                var monitors = _grabber.GetMonitors();
                if (request.MonitorNumber < 1 || request.MonitorNumber > monitors.Count)
                {
                    _logger.LogDebug("Screen capture of Monitor {Number} skipped: there are {Count} monitors", request.MonitorNumber, monitors.Count);

                    return null;
                }

                return _grabber.Capture(monitors[request.MonitorNumber - 1].PhysicalBounds);
            }

            case ScreenCaptureKind.Area:
            case ScreenCaptureKind.Object:
                return await PickFromFrozenScreenAsync(request.Kind == ScreenCaptureKind.Area);

            default:
                throw new ArgumentOutOfRangeException(nameof(request), request.Kind, "Unknown screen capture.");
        }
    }

    private async Task<BitmapSource?> PickFromFrozenScreenAsync(bool pickArea)
    {
        var desktop = _grabber.GetVirtualScreenBounds();
        var frozen = _grabber.Capture(desktop);
        var monitors = _grabber.GetMonitors();

        Int32Rect? bounds;
        if (pickArea)
            bounds = await SelectAreaAsync(monitors, desktop, frozen);
        else
        {
            // The overlays are closed by now, so the window under the point is the one outlined there
            var point = await PickPointAsync(monitors, desktop, frozen);
            bounds = point is var (x, y) ? _grabber.GetWindowBoundsAt(x, y) : null;
        }

        if (bounds is not { } chosen || ScreenGeometry.RelativeTo(chosen, desktop) is not { Width: >= 2, Height: >= 2 } part)
        {
            _logger.LogDebug("Screen capture {Kind} cancelled or empty", pickArea ? "Area" : "Object");

            return null;
        }

        return Crop(frozen, part);
    }

    private async Task<Int32Rect?> SelectAreaAsync(IReadOnlyList<ScreenMonitor> monitors, Int32Rect desktop, BitmapSource frozen)
    {
        var result = new TaskCompletionSource<Int32Rect?>();
        var overlays = ShowOverlays(monitors, desktop, frozen, null, overlay =>
        {
            overlay.AreaSelected += (monitor, fraction) => result.TrySetResult(ScreenGeometry.FromFraction(monitor.PhysicalBounds, fraction));
            overlay.Cancelled += () => result.TrySetResult(null);
        });

        try
        {
            return await result.Task;
        }
        finally
        {
            foreach (var overlay in overlays)
                overlay.Close();
        }
    }

    private async Task<(int X, int Y)?> PickPointAsync(IReadOnlyList<ScreenMonitor> monitors, Int32Rect desktop, BitmapSource frozen)
    {
        var result = new TaskCompletionSource<(int X, int Y)?>();

        // The outline looks through the overlays to the windows under them, which are still where the picture shows them
        var overlayWindows = new HashSet<nint>();
        var overlays = ShowOverlays(monitors, desktop, frozen, (x, y) => _grabber.GetWindowBoundsAt(x, y, overlayWindows), overlay =>
        {
            overlay.PointPicked += (monitor, fraction) => result.TrySetResult(ScreenGeometry.PointFromFraction(monitor.PhysicalBounds, fraction));
            overlay.Cancelled += () => result.TrySetResult(null);
        });
        overlayWindows.UnionWith(overlays.Select(p => new WindowInteropHelper(p).Handle));

        try
        {
            return await result.Task;
        }
        finally
        {
            foreach (var overlay in overlays)
                overlay.Close();
        }
    }

    private static List<ScreenCaptureOverlay> ShowOverlays(IReadOnlyList<ScreenMonitor> monitors, Int32Rect desktop, BitmapSource frozen,
        Func<int, int, Int32Rect?>? findObjectAt, Action<ScreenCaptureOverlay> wire)
    {
        var overlays = new List<ScreenCaptureOverlay>();
        foreach (var monitor in monitors)
        {
            if (ScreenGeometry.RelativeTo(monitor.PhysicalBounds, desktop) is not { } part)
                continue;

            var overlay = new ScreenCaptureOverlay(monitor, Crop(frozen, part), findObjectAt);
            wire(overlay);
            overlay.Show();
            overlays.Add(overlay);
        }

        // Escape reaches the overlay that has the keyboard
        overlays.FirstOrDefault()?.Activate();

        return overlays;
    }

    private async Task SaveAsync(BitmapSource picture, ScreenCaptureKind kind)
    {
        // Saved as Capture Special saves a clip of one Format: only the image, with no Source Application
        var reading = new ClipboardReading([new RawClipboardFormat(_pngFormat, 0, EncodePng(picture))], null, null);
        var clip = await _clipboardService.CaptureSpecialAsync(reading, [_pngFormat]);
        if (clip == null)
        {
            _logger.LogWarning("Screen capture {Kind} could not be made into a clip", kind);

            return;
        }

        if (_configurationService.Configuration.Print.PrintScreenshotsAutomatically)
        {
            lock (_screenshotsToPrintLock)
                _screenshotsToPrint.Add(clip.Id);
        }

        // On the clipboard first, as ClipMate 7 does, marked as ClipMate's own copy so it isn't captured twice
        try
        {
            await _currentClipWriter.PutOnClipboardAsync(clip);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Screen capture {Kind} could not be put on the clipboard; saving it anyway", kind);
        }

        _logger.LogInformation("Screen capture {Kind}: {Width}×{Height}", kind, picture.PixelWidth, picture.PixelHeight);
        _messenger.Send(new ScreenCaptureTakenEvent(clip));
    }

    private static nint FindAnchorWindow()
    {
        var window = Application.Current.Windows.OfType<Window>().Where(IsClipMateWindow).OrderByDescending(p => p.IsActive).FirstOrDefault();

        return window != null ? new WindowInteropHelper(window).Handle : PInvoke.GetForegroundWindow();
    }

    // ClipMate 7 hides Classic, Explorer and the ClipBar; here also the floating clip viewer
    private static List<Window> HideClipMateWindows()
    {
        var hidden = Application.Current.Windows.OfType<Window>().Where(IsClipMateWindow).ToList();
        foreach (var window in hidden)
            window.Hide();

        return hidden;
    }

    private static bool IsClipMateWindow(Window window) =>
        window.IsVisible && window is ClassicWindow or ExplorerWindow or ClipViewerWindow;

    private static BitmapSource Crop(BitmapSource source, Int32Rect part)
    {
        var cropped = new CroppedBitmap(source, part);
        cropped.Freeze();

        return cropped;
    }

    private static byte[] EncodePng(BitmapSource picture)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using var stream = new MemoryStream();
        encoder.Save(stream);

        return stream.ToArray();
    }
}
