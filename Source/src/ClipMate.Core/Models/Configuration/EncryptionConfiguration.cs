namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// Configuration for encryption features.
/// </summary>
public class EncryptionConfiguration
{
    /// <summary>
    /// Gets or sets how many minutes the passphrase dialog offers to remember the encryption key (1 to 60).
    /// After this time, the encryption key will be automatically forgotten.
    /// Default: 1 minute.
    /// </summary>
    public int DefaultKeyRetentionMinutes { get; set; } = 1;

    /// <summary>
    /// Gets or sets whether to automatically lock (forget encryption key) when the screen is locked.
    /// Default: true.
    /// </summary>
    public bool LockOnScreenLock { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to automatically prompt for decryption when selecting encrypted clips.
    /// Default: true.
    /// </summary>
    public bool AutoPromptForDecryption { get; set; } = true;
}
