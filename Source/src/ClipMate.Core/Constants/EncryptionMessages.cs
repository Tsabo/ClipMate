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
    /// Shown when an edit can't be saved encrypted for another reason.
    /// </summary>
    public const string EditNotSaved = "Your edit wasn't saved: it couldn't be encrypted. To change this clip, use Decrypt selected clips first.";
}
