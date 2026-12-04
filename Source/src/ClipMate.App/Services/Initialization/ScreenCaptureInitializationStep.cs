using Microsoft.Extensions.Logging;

namespace ClipMate.App.Services.Initialization;

/// <summary>
/// Creates the <see cref="ScreenCaptureCoordinator" /> at startup: it registers for screen capture commands and
/// hotkeys in its constructor, so it must exist before the first one is sent.
/// </summary>
public class ScreenCaptureInitializationStep : IStartupInitializationStep
{
    // ReSharper disable once NotAccessedField.Local
    private readonly ScreenCaptureCoordinator _coordinator;
    private readonly ILogger<ScreenCaptureInitializationStep> _logger;

    public ScreenCaptureInitializationStep(ScreenCaptureCoordinator coordinator, ILogger<ScreenCaptureInitializationStep> logger)
    {
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public string Name => "Screen Capture";

    /// <inheritdoc />
    public int Order => 80; // After the clip operations (60) and paste target tracking (70)

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("ScreenCaptureCoordinator initialized and ready for screen captures");

        return Task.CompletedTask;
    }
}
