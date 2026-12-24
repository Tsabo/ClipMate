using ClipMate.App.Models;
using ClipMate.App.Services;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Application = System.Windows.Application;

namespace ClipMate.App.Controls;

/// <summary>
/// The picture or the start of the text of a clip in the clip list's thumbnail view. It is read while the thumbnail is on
/// the screen; until then, and for a clip with neither, the clip's icon is shown.
/// </summary>
public partial class ClipThumbnailControl
{
    /// <summary>
    /// Dependency property for the clip shown
    /// </summary>
    public static readonly DependencyProperty ShownClipProperty =
        DependencyProperty.Register(
            nameof(ShownClip),
            typeof(Clip),
            typeof(ClipThumbnailControl),
            new PropertyMetadata(null, (d, _) => ((ClipThumbnailControl)d).Refresh()));

    /// <summary>
    /// Dependency property for the key of the database the clip is in
    /// </summary>
    public static readonly DependencyProperty DatabaseKeyProperty =
        DependencyProperty.Register(
            nameof(DatabaseKey),
            typeof(string),
            typeof(ClipThumbnailControl),
            new PropertyMetadata(null, (d, _) => ((ClipThumbnailControl)d).Refresh()));

    private readonly IMessenger? _messenger;
    private readonly ClipThumbnailReader? _reader;
    private CancellationTokenSource? _reading;

    public ClipThumbnailControl()
        : this((Application.Current as App)?.ServiceProvider.GetService<ClipThumbnailReader>(),
            (Application.Current as App)?.ServiceProvider.GetService<IMessenger>())
    {
    }

    internal ClipThumbnailControl(ClipThumbnailReader? reader, IMessenger? messenger)
    {
        InitializeComponent();

        _reader = reader;
        _messenger = messenger;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>
    /// Gets or sets the clip shown. The list uses the same thumbnail for another clip as it scrolls.
    /// </summary>
    public Clip? ShownClip
    {
        get => (Clip?)GetValue(ShownClipProperty);
        set => SetValue(ShownClipProperty, value);
    }

    /// <summary>
    /// Gets or sets the key of the database the clip is in.
    /// </summary>
    public string? DatabaseKey
    {
        get => (string?)GetValue(DatabaseKeyProperty);
        set => SetValue(DatabaseKeyProperty, value);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _messenger?.UnregisterAll(this);
        _messenger?.Register<ClipUpdatedMessage>(this, (_, message) => OnClipChanged(message.ClipId));
        _messenger?.Register<ClipCacheExpiredMessage>(this, (_, message) => OnClipChanged(message.ClipId));
        Refresh();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _messenger?.UnregisterAll(this);
        Cancel();
        Show(null);
    }

    private void OnClipChanged(Guid clipId) => Dispatcher.InvokeAsync(() =>
    {
        if (ShownClip?.Id == clipId)
            Refresh();
    });

    private async void Refresh()
    {
        Cancel();
        if (!IsLoaded || ShownClip is not { } clip || string.IsNullOrEmpty(DatabaseKey) || _reader == null)
        {
            Show(null);
            return;
        }

        var known = _reader.Find(clip, DatabaseKey);
        Show(known);
        if (known != null)
            return;

        using var reading = new CancellationTokenSource();
        _reading = reading;
        try
        {
            var thumbnail = await _reader.ReadAsync(clip, DatabaseKey, reading.Token);
            if (_reading == reading)
                Show(thumbnail);
        }
        catch (OperationCanceledException)
        {
            // Scrolled away, or another clip is shown here now
        }
        finally
        {
            if (_reading == reading)
                _reading = null;
        }
    }

    private void Show(ClipThumbnail? thumbnail)
    {
        Picture.Source = thumbnail?.Image;
        StartOfText.Text = thumbnail?.Text ?? string.Empty;
        Icon.Text = thumbnail switch
        {
            { IsLocked: true } => "🔒",
            { Image: null, Text: null } or null => ShownClip?.IconGlyph ?? string.Empty,
            var _ => string.Empty,
        };
    }

    private void Cancel()
    {
        _reading?.Cancel();
        _reading = null;
    }
}
