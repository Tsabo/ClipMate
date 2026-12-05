using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace ClipMate.App.Services;

/// <summary>
/// Gives a window its <see cref="WindowVisibilityController" />.
/// </summary>
public class WindowVisibilityControllerFactory
{
    private readonly IConfigurationService _configurationService;
    private readonly ILogger<WindowVisibilityController> _logger;
    private readonly IQuickPasteService _quickPasteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowVisibilityControllerFactory" /> class.
    /// </summary>
    public WindowVisibilityControllerFactory(IConfigurationService configurationService,
        IQuickPasteService quickPasteService,
        ILogger<WindowVisibilityController> logger)
    {
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _quickPasteService = quickPasteService ?? throw new ArgumentNullException(nameof(quickPasteService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Starts applying <paramref name="settings" /> to <paramref name="window" />.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="settings">Picks its saved visibility from the Preferences.</param>
    /// <param name="windowName">Its name in the Transparency dialog and the log.</param>
    public WindowVisibilityController Create(Window window, Func<PreferencesConfiguration, WindowVisibilityConfiguration> settings, string windowName) =>
        new(window, settings(_configurationService.Configuration.Preferences), windowName, _configurationService, _quickPasteService, _logger);
}
