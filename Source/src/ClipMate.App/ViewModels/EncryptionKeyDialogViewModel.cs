using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using ClipMate.Core.Events;
using ClipMate.Platform.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Timer = System.Timers.Timer;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for the encryption key dialog.
/// Manages key retention with timeout and secure memory handling.
/// </summary>
public partial class EncryptionKeyDialogViewModel : ObservableObject, IDisposable
{
    // The range the dialog and the Encryption options offer; a hand-edited setting can be outside it
    private const int _minRetentionMinutes = 1;
    private const int _maxRetentionMinutes = 60;

    // An editor that doesn't answer can't keep a passphrase in memory
    private static readonly TimeSpan _saveTimeout = TimeSpan.FromSeconds(10);

    // Per-clip key tracking
    private static readonly Dictionary<Guid, string> _clipKeyHashes = new();
    private static readonly Dictionary<string, SecureString> _keysByHash = new();
    private static readonly Dictionary<string, DateTime?> _expirationsByHash = new();
    private static readonly Dictionary<string, Timer> _timersByHash = new();

    // How long the user chose to keep each key: minutes, or null until ClipMate shuts down
    private static readonly Dictionary<string, int?> _retentionByHash = new();
    private static IMessenger? _messenger;
    private static readonly Lock _lock = new();

    private SecureString? _currentPassphrase;
    private bool _disposed;

    [ObservableProperty]
    private bool _hideKey = true;

    [ObservableProperty]
    private bool _isExtendedMode;

    [ObservableProperty]
    private string _plainTextPassword = string.Empty;

    [ObservableProperty]
    private bool _rememberForMinutes = true;

    [ObservableProperty]
    private bool _rememberUntilShutdown;

    [ObservableProperty]
    private int _retentionMinutes = 1;

    public EncryptionKeyDialogViewModel(IMessenger messenger)
    {
        // Store messenger for timer callback (static method can't access instance)
        _messenger = messenger;
    }

    /// <summary>
    /// Gets whether a key is currently cached in memory.
    /// </summary>
    public static bool HasCachedKey
    {
        get
        {
            lock (_lock)
            {
                // Check if any non-expired keys exist
                var now = DateTime.Now;
                return _keysByHash.Any(p =>
                {
                    var hash = p.Key;
                    var expiration = _expirationsByHash.GetValueOrDefault(hash);
                    return expiration == null || now < expiration;
                });
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _currentPassphrase?.Dispose();
        _currentPassphrase = null;

        _disposed = true;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Initializes the dialog for encryption (simple mode).
    /// </summary>
    public void InitializeForEncryption() => IsExtendedMode = false;

    /// <summary>
    /// Initializes the dialog for decryption (extended mode with remember options), or with the cached key and how long it was
    /// to be remembered.
    /// </summary>
    /// <param name="retentionMinutes">The minutes to offer for a new key, from the Encryption options.</param>
    public void InitializeForDecryption(int retentionMinutes)
    {
        IsExtendedMode = true;
        RetentionMinutes = Math.Clamp(retentionMinutes, _minRetentionMinutes, _maxRetentionMinutes);

        // Try to use any cached key if available
        lock (_lock)
        {
            if (HasCachedKey)
            {
                // Get first non-expired key
                var now = DateTime.Now;
                var validKey = _keysByHash.FirstOrDefault(kvp =>
                {
                    var expiration = _expirationsByHash.GetValueOrDefault(kvp.Key);
                    return expiration == null || now < expiration;
                });

                if (validKey.Value != null)
                {
                    _currentPassphrase = validKey.Value.Copy();

                    var retention = _retentionByHash.GetValueOrDefault(validKey.Key);
                    RememberUntilShutdown = retention == null;
                    RememberForMinutes = retention != null;
                    if (retention != null)
                        RetentionMinutes = retention.Value;
                }
            }
        }
    }

    /// <summary>
    /// Sets the passphrase from the PasswordBox.
    /// </summary>
    public void SetPassphrase(SecureString securePassword)
    {
        _currentPassphrase?.Dispose();
        _currentPassphrase = securePassword.Copy();
    }

    /// <summary>
    /// Gets the current passphrase as a SecureString.
    /// </summary>
    public SecureString? GetPassphrase() => _currentPassphrase?.Copy();

    /// <summary>
    /// Caches the key in memory with the configured retention settings.
    /// Associates the key with the specified clip ID.
    /// </summary>
    public void CacheKey(Guid clipId)
    {
        if (_currentPassphrase == null || _currentPassphrase.Length == 0)
            return;

        lock (_lock)
        {
            // Compute hash of passphrase for deduplication
            var keyHash = ComputeKeyHash(_currentPassphrase);

            // Track which key this clip uses
            _clipKeyHashes[clipId] = keyHash;

            if (!_keysByHash.ContainsKey(keyHash))
                _keysByHash[keyHash] = _currentPassphrase.Copy();

            // The latest choice replaces the one before, starting its time again
            StopTimer(keyHash);
            _retentionByHash[keyHash] = RememberForMinutes
                ? RetentionMinutes
                : null;

            if (!RememberForMinutes) // RememberUntilShutdown or neither (treat as RememberUntilShutdown)
            {
                _expirationsByHash[keyHash] = null;
                return;
            }

            _expirationsByHash[keyHash] = DateTime.Now.AddMinutes(RetentionMinutes);

            StartTimer(keyHash, RetentionMinutes);
        }
    }

    /// <summary>
    /// Starts the time the passphrase that opened a clip is remembered again.
    /// </summary>
    /// <param name="clipId">The clip.</param>
    /// <param name="minutes">The minutes it is remembered, or null until ClipMate shuts down.</param>
    /// <returns>False if the passphrase is no longer remembered.</returns>
    public static bool TryRestartTime(Guid clipId, out int? minutes)
    {
        lock (_lock)
        {
            minutes = null;
            if (!_clipKeyHashes.TryGetValue(clipId, out var keyHash) || !_keysByHash.ContainsKey(keyHash))
                return false;

            minutes = _retentionByHash.GetValueOrDefault(keyHash);
            if (minutes is not { } value)
                return true;

            StopTimer(keyHash);
            _expirationsByHash[keyHash] = DateTime.Now.AddMinutes(value);
            StartTimer(keyHash, value);
            return true;
        }
    }

    private static void StartTimer(string keyHash, int minutes)
    {
        var timer = new Timer(minutes * 60 * 1000);
        timer.Elapsed += (_, _) => UiThread.Run(() => _ = ForgetExpiredKeyAsync(keyHash));
        timer.AutoReset = false;
        timer.Start();
        _timersByHash[keyHash] = timer;
    }

    /// <summary>
    /// Gets the passphrase that opened a clip, or null if it is no longer remembered.
    /// </summary>
    public static SecureString? GetPassphraseForClip(Guid clipId)
    {
        lock (_lock)
        {
            // A passphrase whose time is up is still here while the edits made with it are saved
            return _clipKeyHashes.TryGetValue(clipId, out var keyHash) &&
                   _keysByHash.TryGetValue(keyHash, out var passphrase)
                ? passphrase.Copy()
                : null;
        }
    }

    /// <summary>
    /// Computes a hash of the passphrase for key deduplication.
    /// </summary>
    private static string ComputeKeyHash(SecureString passphrase)
    {
        // Convert SecureString to string temporarily for hashing
        var unmanagedString = IntPtr.Zero;
        try
        {
            unmanagedString = Marshal.SecureStringToGlobalAllocUnicode(passphrase);
            var passphraseString = Marshal.PtrToStringUni(unmanagedString);
            if (passphraseString == null)
                return string.Empty;

            // Compute SHA256 hash
            var bytes = Encoding.UTF8.GetBytes(passphraseString);
            var hash = SHA256.HashData(bytes);
            Array.Clear(bytes, 0, bytes.Length);
            return Convert.ToBase64String(hash);
        }
        finally
        {
            if (unmanagedString != IntPtr.Zero)
                Marshal.ZeroFreeGlobalAllocUnicode(unmanagedString);
        }
    }

    /// <summary>
    /// Forgets a passphrase whose time is up, once the edits that need it are saved, and has the clips locked.
    /// </summary>
    internal static async Task ForgetExpiredKeyAsync(string keyHash)
    {
        try
        {
            var request = new SaveClipEditsRequest();
            _messenger?.Send(request);
            await request.Completion.WaitAsync(_saveTimeout);
        }
        catch (Exception ex)
        {
            // The passphrase is forgotten on time, saved or not
            Trace.TraceWarning($"Edits not saved before the passphrase was forgotten: {ex.Message}");
        }

        lock (_lock)
        {
            // Its time started again while the edits were saved
            if (_expirationsByHash.GetValueOrDefault(keyHash) is { } expiration && DateTime.Now < expiration.AddSeconds(-1))
                return;

            ForgetKeyByHash(keyHash);
        }

        // Sent outside the lock: the editors and the clip list handle it on the UI thread
        _messenger?.Send(new EncryptionKeyExpiredEvent());
    }

    /// <summary>
    /// Forgets keys for specific clips.
    /// </summary>
    public static void ForgetKeysForClips(IEnumerable<Guid> clipIds)
    {
        lock (_lock)
        {
            var keyHashesToCheck = new HashSet<string>();

            foreach (var item in clipIds)
            {
                if (_clipKeyHashes.Remove(item, out var keyHash))
                {
                    keyHashesToCheck.Add(keyHash);
                }
            }

            // For each key hash, check if any clips still use it
            foreach (var item in keyHashesToCheck)
            {
                if (!_clipKeyHashes.ContainsValue(item))
                {
                    // No more clips use this key - remove it
                    ForgetKeyByHash(item);
                }
            }
        }
    }

    /// <summary>
    /// Forgets a specific key by its hash.
    /// </summary>
    private static void ForgetKeyByHash(string keyHash)
    {
        if (_keysByHash.TryGetValue(keyHash, out var key))
        {
            key.Dispose();
            _keysByHash.Remove(keyHash);
        }

        _expirationsByHash.Remove(keyHash);
        _retentionByHash.Remove(keyHash);
        StopTimer(keyHash);
    }

    private static void StopTimer(string keyHash)
    {
        if (!_timersByHash.Remove(keyHash, out var timer))
            return;

        timer.Stop();
        timer.Dispose();
    }

    /// <summary>
    /// Forgets (clears) all cached encryption keys from memory.
    /// </summary>
    public static void ForgetKey()
    {
        lock (_lock)
        {
            _clipKeyHashes.Clear();

            foreach (var item in _keysByHash.Values)
                item.Dispose();

            _keysByHash.Clear();

            _expirationsByHash.Clear();
            _retentionByHash.Clear();

            foreach (var item in _timersByHash.Values)
            {
                item.Stop();
                item.Dispose();
            }

            _timersByHash.Clear();
        }
    }

    [RelayCommand]
    private void Ok()
    {
        // Note: CacheKey will be called by the coordinator after successful decryption
        // with the actual clip ID, since we don't know it here
    }

    [RelayCommand]
    private void Help()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "https://jeremy.browns.info/ClipMate/options/",
            UseShellExecute = true,
        });
    }
}
