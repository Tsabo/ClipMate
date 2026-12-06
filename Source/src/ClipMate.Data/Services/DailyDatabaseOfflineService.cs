using ClipMate.Core.Services.Abstractions;
using ClipMate.Platform;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ClipMate.Data.Services;

/// <summary>
/// Whether ClipMate has closed its databases for the night (<see cref="DailyDatabaseOfflineService" />).
/// </summary>
public interface IDailyDatabaseOffline
{
    /// <summary>
    /// True from the daily offline time until the user is back at the computer. Background work that would open the
    /// databases, such as scheduled maintenance, waits while this is true.
    /// </summary>
    bool IsOffline { get; }
}

/// <summary>
/// ClipMate 7's <b>Set Offline Daily</b>: once a day, at the time set on the Databases options page, ClipMate closes its
/// databases so backup, antivirus, defrag and other disk tools can read the files without "file in use" errors.
/// ClipMate opens them again the next time it uses them, such as when a clip is captured; until the user is back,
/// scheduled maintenance leaves them closed.
/// </summary>
/// <remarks>
/// Database contexts are short-lived, so the only files held open between uses are pooled SQLite connections.
/// Clearing the pools closes them, and closing the last connection to a database in WAL mode also checkpoints and
/// removes its -wal and -shm files, leaving just the database file.
/// </remarks>
public sealed class DailyDatabaseOfflineService : IHostedService, IDailyDatabaseOffline, IDisposable
{
    // How often the time is checked, and how recent input must be to count as the user being back
    private static readonly TimeSpan _checkInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _activeThreshold = TimeSpan.FromMinutes(1);

    private readonly IConfigurationService _configurationService;
    private readonly IWin32IdleDetector _idleDetector;
    private readonly ILogger<DailyDatabaseOfflineService> _logger;
    private readonly Action _closeConnections;
    private readonly object _lock = new();
    private DateTime _lastCheck;
    private Timer? _timer;
    private volatile bool _isOffline;

    public DailyDatabaseOfflineService(IConfigurationService configurationService,
        IWin32IdleDetector idleDetector,
        ILogger<DailyDatabaseOfflineService> logger)
        : this(configurationService, idleDetector, logger, SqliteConnection.ClearAllPools)
    {
    }

    internal DailyDatabaseOfflineService(IConfigurationService configurationService,
        IWin32IdleDetector idleDetector,
        ILogger<DailyDatabaseOfflineService> logger,
        Action closeConnections)
    {
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        _idleDetector = idleDetector ?? throw new ArgumentNullException(nameof(idleDetector));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _closeConnections = closeConnections ?? throw new ArgumentNullException(nameof(closeConnections));
        _lastCheck = DateTime.Now;
    }

    /// <inheritdoc />
    public bool IsOffline => _isOffline;

    /// <inheritdoc />
    public void Dispose() => _timer?.Dispose();

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // The offline time is caught only as it passes, not on starting up after it
        lock (_lock)
            _lastCheck = DateTime.Now;

        _timer = new Timer(_ => Check(DateTime.Now), null, _checkInterval, _checkInterval);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Change(Timeout.Infinite, 0);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Closes the databases if the offline time has passed since the last check, and ends the offline period once the
    /// user is back. Runs every minute.
    /// </summary>
    internal void Check(DateTime now)
    {
        try
        {
            DateTime previous;
            lock (_lock)
            {
                previous = _lastCheck;
                _lastCheck = now;
            }

            if (_isOffline && !_idleDetector.IsIdle(_activeThreshold))
            {
                _isOffline = false;
                _logger.LogInformation("User is back: scheduled maintenance may open the databases again");
            }

            var preferences = _configurationService.Configuration.Preferences;
            if (!preferences.SetOfflineDaily || !HasPassed(preferences.SetOfflineDailyAt, previous, now))
                return;

            _isOffline = true;
            _closeConnections();
            _logger.LogInformation("Closed the databases for the daily offline time ({Time}) so other programs can back them up; " +
                                   "they open again the next time ClipMate uses them", preferences.SetOfflineDailyAt);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error closing the databases for the daily offline time");
        }
    }

    /// <summary>
    /// Whether the time of day <paramref name="timeOfDay" /> came after <paramref name="previous" /> and by
    /// <paramref name="now" />. A gap of more than a day (the computer slept) still counts once.
    /// </summary>
    internal static bool HasPassed(TimeSpan timeOfDay, DateTime previous, DateTime now)
    {
        if (now <= previous)
            return false;

        // The first time it is that time of day after the previous check
        var next = previous.Date + timeOfDay;
        if (next <= previous)
            next = next.AddDays(1);

        return next <= now;
    }
}
