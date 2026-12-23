using System.IO;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClipMate.App.ViewModels;

/// <summary>
/// What the Database properties dialog needs to check whether a Database can be shared with Peers.
/// </summary>
/// <param name="SharedDatabases">Finds a Shared Database that already uses the same Database ID.</param>
/// <param name="DatabaseIds">Gives a Database a new Database ID.</param>
/// <param name="OtherDatabases">The other configured Databases, as currently edited.</param>
public sealed record DatabaseSharingContext(
    ISharedDatabaseService SharedDatabases,
    IDatabaseIdService DatabaseIds,
    IReadOnlyList<DatabaseConfiguration> OtherDatabases);

/// <summary>
/// ViewModel for the DatabaseEditDialog.
/// </summary>
public partial class DatabaseEditViewModel : ObservableObject
{
    private const string _databaseIdNotAssignedText = "Assigned when the database is opened";

    private int _checkVersion;

    /// <summary>
    /// Read-only display of the permanent Database ID stored in the database file.
    /// </summary>
    [ObservableProperty]
    private string _databaseIdText = _databaseIdNotAssignedText;

    [ObservableProperty]
    private string _databaseName = "My Clips";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReadOnlyConflictMessage), nameof(HasReadOnlyConflict), nameof(CanAccept))]
    private string _databaseFilePath = string.Empty;

    [ObservableProperty]
    private bool _autoLoad = true;

    [ObservableProperty]
    private bool _multiUser;

    [ObservableProperty]
    private string _userName = Environment.UserName;

    [ObservableProperty]
    private bool _allowBackup = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReadOnlyConflictMessage), nameof(HasReadOnlyConflict), nameof(CanAccept))]
    private bool _readOnly;

    private bool _wasReadOnly;

    [ObservableProperty]
    private int _purgeDays = 7;

    [ObservableProperty]
    private CleanupMethod _cleanupMethod = CleanupMethod.AtStartup;

    /// <summary>
    /// Whether paired Devices can browse this Database (read-only) while networking is on.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAccept))]
    private bool _shareWithPeers;

    /// <summary>
    /// Why this Database cannot be shared, or null when it can.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasShareConflict), nameof(CanAccept))]
    [NotifyCanExecuteChangedFor(nameof(GiveNewDatabaseIdCommand))]
    private string? _shareConflictMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAccept))]
    private bool _isCheckingSharing;

    private DatabaseSharingContext? _sharing;

    // A new Database starts with the defaults
    private DatabaseConfiguration _originalConfig = new();

    /// <summary>
    /// True when another Shared Database already uses this Database's Database ID.
    /// </summary>
    public bool HasShareConflict => ShareConflictMessage != null;

    /// <summary>
    /// Why this Database cannot be read-only, or null when it can.
    /// </summary>
    public string? ReadOnlyConflictMessage
    {
        get
        {
            if (!ReadOnly)
                return null;

            if (_sharing != null && _sharing.OtherDatabases.All(p => p.ReadOnly))
                return "At least one database must not be read-only, so ClipMate has somewhere to save new clips.";

            // Nothing is created in a read-only Database, so a new one would never get its file
            return !_wasReadOnly && !string.IsNullOrWhiteSpace(DatabaseFilePath) &&
                   !File.Exists(Environment.ExpandEnvironmentVariables(DatabaseFilePath))
                ? "This database's file doesn't exist yet. Turn off Read Only until ClipMate has created it."
                : null;
        }
    }

    /// <summary>
    /// True when Read Only is on for a Database that cannot be read-only.
    /// </summary>
    public bool HasReadOnlyConflict => ReadOnlyConflictMessage != null;

    /// <summary>
    /// False while sharing is turned on for a Database that cannot be shared (or is still being checked), or Read Only for
    /// one that cannot be read-only.
    /// </summary>
    public bool CanAccept => !HasReadOnlyConflict && (!ShareWithPeers || !HasShareConflict && !IsCheckingSharing);

    /// <summary>
    /// Sets the Database ID shown in the dialog; null when the database does not have one yet.
    /// </summary>
    public void SetDatabaseId(Guid? databaseId) =>
        DatabaseIdText = databaseId?.ToString("D") ?? _databaseIdNotAssignedText;

    /// <summary>
    /// Turns on checking that this Database can be shared: two Shared Databases with one Database ID (a copied file
    /// keeps its ID) cannot be told apart by Peers, so sharing such a Database is refused until it gets a new ID.
    /// </summary>
    public void UseSharingChecks(DatabaseSharingContext sharing)
    {
        _sharing = sharing ?? throw new ArgumentNullException(nameof(sharing));
        OnPropertyChanged(nameof(ReadOnlyConflictMessage));
        OnPropertyChanged(nameof(HasReadOnlyConflict));
        OnPropertyChanged(nameof(CanAccept));
        _ = CheckSharingAsync();
    }

    /// <summary>
    /// Checks whether this Database can be shared, setting <see cref="ShareConflictMessage" />.
    /// </summary>
    public async Task CheckSharingAsync()
    {
        var version = Interlocked.Increment(ref _checkVersion);
        if (!ShareWithPeers || _sharing == null || string.IsNullOrWhiteSpace(DatabaseFilePath))
        {
            IsCheckingSharing = false;
            ShareConflictMessage = null;
            return;
        }

        IsCheckingSharing = true;
        string? message;
        try
        {
            var conflict = await _sharing.SharedDatabases.FindDatabaseIdConflictAsync(DatabaseFilePath, _sharing.OtherDatabases);
            message = conflict == null
                ? null
                : $"“{conflict.Name}” is already shared with the same Database ID, probably because one database file " +
                  "was copied from the other. Peers could not tell the two apart, so this Database can be shared only once it has its own Database ID.";
        }
        catch (Exception ex)
        {
            message = $"Could not check whether this Database can be shared: {ex.Message}";
        }

        if (version != Volatile.Read(ref _checkVersion))
            return; // A newer check started meanwhile

        ShareConflictMessage = message;
        IsCheckingSharing = false;
    }

    public void LoadFrom(DatabaseConfiguration config)
    {
        _originalConfig = config;
        DatabaseName = config.Name;
        DatabaseFilePath = config.FilePath;
        AutoLoad = config.AutoLoad;
        MultiUser = config.MultiUser;
        UserName = config.UserName;
        AllowBackup = config.AllowBackup;
        _wasReadOnly = config.ReadOnly;
        ReadOnly = config.ReadOnly;
        PurgeDays = config.PurgeDays;
        CleanupMethod = config.CleanupMethod;
        ShareWithPeers = config.ShareWithPeers;
    }

    public DatabaseConfiguration ToConfiguration()
    {
        // Every setting of the original, with only the ones the dialog shows updated
        var configuration = _originalConfig.Clone();
        configuration.Name = DatabaseName;
        configuration.FilePath = DatabaseFilePath;
        configuration.AutoLoad = AutoLoad;
        configuration.MultiUser = MultiUser;
        configuration.UserName = UserName;
        configuration.AllowBackup = AllowBackup;
        configuration.ReadOnly = ReadOnly;
        configuration.PurgeDays = PurgeDays;
        configuration.CleanupMethod = CleanupMethod;
        configuration.ShareWithPeers = ShareWithPeers;
        return configuration;
    }

    /// <summary>
    /// Gives this Database's file a new Database ID, so it can be shared alongside the Database it was copied from.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasShareConflict))]
    private async Task GiveNewDatabaseIdAsync()
    {
        if (_sharing == null)
            return;

        try
        {
            SetDatabaseId(await _sharing.DatabaseIds.AssignNewDatabaseIdAsync(DatabaseFilePath));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShareConflictMessage = $"Could not give this Database a new ID: {ex.Message}";
            return;
        }

        await CheckSharingAsync();
    }

    partial void OnShareWithPeersChanged(bool value) => _ = CheckSharingAsync();

    partial void OnDatabaseFilePathChanged(string value) => _ = CheckSharingAsync();
}
