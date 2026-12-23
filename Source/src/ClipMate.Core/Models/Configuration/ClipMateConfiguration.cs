namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// Root configuration for ClipMate application.
/// </summary>
public class ClipMateConfiguration
{
    /// <summary>
    /// Gets or sets the configuration file format version.
    /// </summary>
    public int Version { get; set; } = 1;

    /// <summary>
    /// Gets or sets general application preferences.
    /// </summary>
    public PreferencesConfiguration Preferences { get; set; } = new();

    /// <summary>
    /// Gets or sets hotkey configuration.
    /// </summary>
    public HotkeyConfiguration Hotkeys { get; set; } = new();

    /// <summary>
    /// Gets or sets database configurations.
    /// Key is the database identifier, value is the database configuration.
    /// </summary>
    public Dictionary<string, DatabaseConfiguration> Databases { get; set; } = new();

    /// <summary>
    /// Gets or sets application-specific clipboard format profiles.
    /// Key is the application name, value is the profile configuration.
    /// </summary>
    public Dictionary<string, ApplicationProfile> ApplicationProfiles { get; set; } = new();

    /// <summary>
    /// Gets or sets the name of the default/active database.
    /// </summary>
    public string? DefaultDatabase { get; set; }

    /// <summary>
    /// Gets or sets the list of recently used emojis with usage statistics.
    /// </summary>
    public List<RecentEmoji> RecentEmojis { get; set; } = [];

    /// <summary>
    /// Gets or sets the Monaco Editor configuration settings.
    /// </summary>
    public MonacoEditorConfiguration MonacoEditor { get; set; } = new();

    /// <summary>
    /// Gets or sets the list of saved search queries.
    /// These are stored in configuration and shared across all databases.
    /// </summary>
    public List<SavedSearchQuery> SavedSearchQueries { get; set; } = [];

    /// <summary>
    /// Gets or sets the directories configuration.
    /// </summary>
    public DirectoriesConfiguration Directories { get; set; } = new();

    /// <summary>
    /// Gets or sets the export/import configuration.
    /// </summary>
    public ExportConfiguration Export { get; set; } = new();

    /// <summary>
    /// Gets or sets the encryption configuration.
    /// </summary>
    public EncryptionConfiguration Encryption { get; set; } = new();

    /// <summary>
    /// Gets or sets the print configuration.
    /// </summary>
    public PrintConfiguration Print { get; set; } = new();

    /// <summary>
    /// Gets or sets the appearance/theming configuration.
    /// </summary>
    public AppearanceConfiguration Appearance { get; set; } = new();

    /// <summary>
    /// Gets or sets the choices in the Text Cleanup Options dialog.
    /// </summary>
    public TextCleanupConfiguration TextCleanup { get; set; } = new();

    /// <summary>
    /// Gets or sets the Peer networking configuration.
    /// </summary>
    public NetworkingConfiguration Networking { get; set; } = new();

    /// <summary>
    /// Gets or sets the Peer records (Devices this Device has completed Pairing with). Use <see cref="Services.IPeerStore" />.
    /// </summary>
    public List<PeerConfiguration> Peers { get; set; } = [];

    /// <summary>
    /// Gets or sets the reset to carry out the next time ClipMate starts. Use <see cref="SettingsReset" />.
    /// </summary>
    public PendingSettingsReset PendingSettingsReset { get; set; }

    /// <summary>
    /// Whether Read Only is set in the properties of the configured Database with this key or file path. A Database is
    /// also looked up by path because some callers only know its file.
    /// </summary>
    public bool IsDatabaseReadOnly(string databaseKeyOrPath)
    {
        var path = Databases.TryGetValue(databaseKeyOrPath, out var configured)
            ? configured.FilePath
            : databaseKeyOrPath;

        if (configured is { ReadOnly: true })
            return true;

        if (string.IsNullOrWhiteSpace(path))
            return false;

        var fullPath = GetFullPath(path);

        return Databases.Values.Any(p => p.ReadOnly && !string.IsNullOrWhiteSpace(p.FilePath) &&
                                         string.Equals(GetFullPath(p.FilePath), fullPath, StringComparison.OrdinalIgnoreCase));

        static string GetFullPath(string filePath) => Path.GetFullPath(Environment.ExpandEnvironmentVariables(filePath));
    }
}
