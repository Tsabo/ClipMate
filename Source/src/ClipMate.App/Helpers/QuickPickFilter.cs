using ClipMate.Core.Models;

namespace ClipMate.App.Helpers;

/// <summary>
/// What has been typed for QuickPick, which filters the clip list by part of a title: "?" starts it, as in ClipMate 7
/// (manual, Lesson 6).
/// </summary>
public sealed class QuickPickFilter
{
    /// <summary>
    /// The character that starts QuickPick, kept in front of the text.
    /// </summary>
    public const string Trigger = "?";

    /// <summary>
    /// The characters needed before clips are filtered, ClipMate 7's default for its <c>QuickPickThreshold</c> setting.
    /// </summary>
    public const int MinimumLength = 2;

    /// <summary>
    /// The text typed so far, starting with <see cref="Trigger" />; empty when QuickPick is off.
    /// </summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>
    /// Whether QuickPick is on.
    /// </summary>
    public bool IsActive => Text.Length > 0;

    /// <summary>
    /// How many more characters are needed before clips are filtered.
    /// </summary>
    public int CharactersNeeded => Math.Max(0, MinimumLength - SearchText.Length);

    private string SearchText => IsActive
        ? Text[Trigger.Length..]
        : string.Empty;

    /// <summary>
    /// Takes typed text: starts QuickPick when it is off and the text is "?", and adds to the filter when it is on.
    /// </summary>
    /// <returns>Whether QuickPick used the text.</returns>
    public bool Type(string text)
    {
        if (string.IsNullOrEmpty(text) || text.Any(char.IsControl) || (!IsActive && text != Trigger))
            return false;

        Text += text;
        return true;
    }

    /// <summary>
    /// Removes the last character. Removing the "?" ends QuickPick.
    /// </summary>
    public void Backspace()
    {
        if (!IsActive)
            return;

        var length = Text.Length - 1;
        if (length > 0 && char.IsSurrogatePair(Text, length - 1))
            length--;

        Text = Text[..length];
    }

    /// <summary>
    /// Ends QuickPick.
    /// </summary>
    public void End() => Text = string.Empty;

    /// <summary>
    /// Whether the clip's title contains the text typed, in any case. A locked encrypted clip matches only by a title the
    /// user gave it, since its own title isn't shown.
    /// </summary>
    public bool Matches(Clip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);

        if (!IsActive || CharactersNeeded > 0 || clip is { Encrypted: true, IsDecrypted: false, CustomTitle: false })
            return false;

        return clip.DisplayTitle.Contains(SearchText, StringComparison.CurrentCultureIgnoreCase);
    }
}
