namespace ClipMate.Core.Constants;

/// <summary>
/// Messages about encrypted clips shown to the user.
/// </summary>
public static class EncryptionMessages
{
    /// <summary>
    /// Shown when an edit can't be saved encrypted because the clip's passphrase is no longer remembered.
    /// </summary>
    public const string EditNeedsPassphrase = "Your edit wasn't saved: this clip is encrypted and ClipMate no longer remembers its passphrase. Lock the clip, unlock it and edit it again.";

    /// <summary>
    /// Shown when a clip isn't copied or pasted because it is locked.
    /// </summary>
    public const string LockedNotCopied = "This clip wasn't copied: it is encrypted and locked. Unlock it with its passphrase first.";

    /// <summary>
    /// Shown when an edit can't be saved encrypted for another reason.
    /// </summary>
    public const string EditNotSaved = "Your edit wasn't saved: it couldn't be encrypted. To change this clip, use Decrypt selected clips first.";
}
