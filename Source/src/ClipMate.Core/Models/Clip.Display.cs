using System.ComponentModel;

namespace ClipMate.Core.Models;

/// <summary>
/// Partial class for Clip containing display-related computed properties.
/// These properties are used for UI binding in the ClipMate DataGrid. Only <see cref="CollectionDisplay" />, which
/// can be filled in after the clip is shown, raises <see cref="PropertyChanged" />.
/// </summary>
public partial class Clip : INotifyPropertyChanged
{
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Gets the display title for the clip.
    /// Returns the stored Title field, computing a fallback only if Title is empty.
    /// For encrypted clips without CustomTitle, displays "This clip is encrypted - unable to display.".
    /// Title is set at capture time and only updated when text is edited IF
    /// AutoChangeClipTitles setting is enabled AND CustomTitle flag is false.
    /// When CustomTitle=true (user manually renamed), title never auto-updates.
    /// </summary>
    public string DisplayTitle
    {
        get
        {
            // For encrypted clips without custom title, show generic label
            // But allow temporarily decrypted clips (IsDecrypted=true) to show their title
            if (Encrypted && !IsDecrypted && !CustomTitle)
                return "This clip is encrypted - unable to display.";

            // Return the stored Title if available
            if (!string.IsNullOrWhiteSpace(Title))
                return Title;

            // Fallback: compute from content only if Title is empty
            // For text-based clips, use first 50 characters
            if (!string.IsNullOrWhiteSpace(TextContent))
            {
                var text = TextContent.Trim().Replace("\r\n", " ").Replace("\n", " ");

                return text.Length <= 50
                    ? text
                    : text[..50] + "...";
            }

            // For images
            if (Type == ClipType.Image)
                return "[Image]";

            // For files
            if (Type == ClipType.Files && !string.IsNullOrWhiteSpace(FilePathsJson))
                return "[Files]";

            // Final fallback
            return "[Empty Clip]";
        }
    }

    /// <summary>
    /// Whether this clip has text format available (CF_TEXT/CF_UNICODETEXT).
    /// Set during repository load operations. NOT stored in Clips table.
    /// </summary>
    public bool HasText { get; set; }

    /// <summary>
    /// Whether this clip has RTF format available (CF_RTF).
    /// Set during repository load operations. NOT stored in Clips table.
    /// </summary>
    public bool HasRtf { get; set; }

    /// <summary>
    /// Whether this clip has HTML format available (HTML Format).
    /// Set during repository load operations. NOT stored in Clips table.
    /// </summary>
    public bool HasHtml { get; set; }

    /// <summary>
    /// Whether this clip has bitmap format available (CF_BITMAP/CF_DIB).
    /// Set during repository load operations. NOT stored in Clips table.
    /// </summary>
    public bool HasBitmap { get; set; }

    /// <summary>
    /// Whether this clip has file list format available (CF_HDROP).
    /// Set during repository load operations. NOT stored in Clips table.
    /// </summary>
    public bool HasFiles { get; set; }

    /// <summary>
    /// Gets whether this clip has a picture/metafile.
    /// </summary>
    public bool HasPicture => Type == ClipType.Image && ImageData != null;

    /// <summary>
    /// Gets the source application display name (short name from full path if needed).
    /// </summary>
    public string SourceDisplay =>
        string.IsNullOrWhiteSpace(SourceApplicationName)
            ? string.Empty
            : Path.GetFileNameWithoutExtension(SourceApplicationName)?.ToUpperInvariant() ?? SourceApplicationName;

    /// <summary>
    /// The collection the clip is in, and its folder if it has one ("Inbox › Projects"), named by the clip's own
    /// Database. Set by the clip list while it shows search results, once that Database's tree arrives; empty until
    /// then, and when the names could not be read. NOT stored in Clips table.
    /// </summary>
    public string CollectionDisplay
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CollectionDisplay)));
        }
    } = string.Empty;

    /// <summary>
    /// Gets formatted size string (bytes, K, M).
    /// </summary>
    public string SizeDisplay
    {
        get
        {
            if (Size < 1024)
                return Size.ToString();

            if (Size < 1024 * 1024)
                return $"{Size / 1024}K";

            return $"{Size / (1024 * 1024)}M";
        }
    }

    /// <summary>
    /// Gets formatted username (Creator or UserId).
    /// </summary>
    public string UserDisplay => Creator ?? (UserId.HasValue
        ? $"User {UserId}"
        : string.Empty);

    /// <summary>
    /// Gets the primary icon type for the first column.
    /// Based on ClipMate 7.5 icon priority: Bitmap > Picture > RTF > HTML > Files > Text
    /// </summary>
    public string IconType
    {
        get
        {
            if (HasBitmap)
                return "Bitmap";

            if (HasPicture)
                return "Picture";

            if (HasRtf)
                return "RichText";

            if (HasHtml)
                return "HTML";

            if (HasFiles)
                return "Files";

            if (HasText)
                return "Text";

            return "Unknown";
        }
    }

    /// <summary>
    /// Icon glyph string representing all available formats.
    /// Set during repository load operations. NOT stored in Clips table.
    /// </summary>
    public string IconGlyph { get; set; } = "❓";

    /// <summary>
    /// Sets <see cref="IconGlyph" /> from the format flags, the macro flag and the encryption state, the same way the
    /// clip repository does when it loads format flags. Used for clips whose flags arrive from elsewhere (a Peer).
    /// </summary>
    public void RefreshIconGlyph()
    {
        var icons = string.Concat(
            Macro ? "⌨" : string.Empty,
            HasBitmap ? "🖼" : string.Empty,
            HasRtf ? "🅰" : string.Empty,
            HasHtml ? "🌐" : string.Empty,
            HasFiles ? "📁" : string.Empty,
            HasText ? "📄" : string.Empty);

        var lockIcon = Encrypted
            ? IsDecrypted ? "🔓" : "🔒"
            : string.Empty;

        IconGlyph = lockIcon + (icons.Length > 0 ? icons : "❓");
    }

    /// <summary>
    /// Shows this encrypted clip as unlocked, with its decrypted title.
    /// </summary>
    /// <param name="title">The decrypted title, or null to keep the title it has.</param>
    public void ShowUnlocked(string? title)
    {
        if (!IsDecrypted)
            LockedTitle = Title;

        IsDecrypted = true;
        Title = title ?? Title;
        IconGlyph = IconGlyph.Replace("🔒", "🔓");
    }

    /// <summary>
    /// Shows this encrypted clip as locked, and drops its decrypted title and content.
    /// </summary>
    public void ShowLocked()
    {
        if (IsDecrypted)
        {
            Title = LockedTitle ?? Title;
            TextContent = null;
            RtfContent = null;
            HtmlContent = null;
            ImageData = null;
        }

        LockedTitle = null;
        IsDecrypted = false;
        IconGlyph = IconGlyph.Replace("🔓", "🔒");
    }

    /// <summary>
    /// Gets the CapturedAt timestamp formatted for display based on user preferences.
    /// By default, shows the time in the viewer's local timezone.
    /// Can be configured to show original captured timezone via ShowTimestampsInLocalTime setting.
    /// </summary>
    public DateTimeOffset CapturedAtDisplay
    {
        get
        {
            // TODO: Read ShowTimestampsInLocalTime from configuration service
            // For now, default to showing in local time (most common use case)
            var showInLocalTime = true;

            return showInLocalTime
                ? CapturedAt.ToLocalTime()
                : CapturedAt;
        }
    }
}
