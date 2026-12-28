using Microsoft.Extensions.Logging;
using Tomlyn;
using Tomlyn.Serialization;

namespace ClipMate.Core.Models.Configuration;

/// <summary>
/// General application preferences.
/// </summary>
public class PreferencesConfiguration
{
    /// <summary>
    /// Gets or sets whether auto-capture is enabled at startup.
    /// </summary>
    public bool AutoCaptureAtStartup { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to show the system tray icon.
    /// </summary>
    public bool ShowTrayIcon { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to show the application in the Windows taskbar.
    /// </summary>
    public bool ShowTaskbarIcon { get; set; } = true;

    /// <summary>
    /// Gets or sets the action to perform when left-clicking the system tray icon.
    /// </summary>
    public IconLeftClickAction TrayIconLeftClickAction { get; set; } = IconLeftClickAction.ShowExplorerWindow;

    /// <summary>
    /// Gets or sets where the ClipBar popup window should appear.
    /// </summary>
    public ClipBarPopupLocation ClipBarPopupLocation { get; set; } = ClipBarPopupLocation.RememberLastLocation;

    /// <summary>
    /// Gets or sets the last remembered position of the ClipBar window (format: "X,Y").
    /// Used when ClipBarPopupLocation is set to RememberLastLocation.
    /// </summary>
    public string? ClipBarLastPosition { get; set; }

    /// <summary>
    /// Gets or sets the visibility of Classic opened from the tray, taskbar or menus (ClipMate 7's <c>visRotate</c>,
    /// Normal by default).
    /// </summary>
    public WindowVisibilityConfiguration ClassicVisibility { get; set; } = new();

    /// <summary>
    /// Gets or sets the visibility of Classic opened by the hotkey, which has its own size and position (ClipMate 7's
    /// <c>BVisRotate</c> for the ClipBar's Classic, Auto-Hide by default).
    /// </summary>
    public WindowVisibilityConfiguration ClassicHotkeyVisibility { get; set; } = new() { Mode = WindowVisibility.AutoHide };

    /// <summary>
    /// Gets or sets the visibility of Explorer.
    /// </summary>
    public WindowVisibilityConfiguration ExplorerVisibility { get; set; } = new();

    /// <summary>
    /// Gets or sets the visibility of the floating clip viewer (ClipMate 7's floating editor).
    /// </summary>
    public WindowVisibilityConfiguration ClipViewerVisibility { get; set; } = new();

    /// <summary>
    /// Gets or sets whether ClipMate Classic window is in dropped-down state.
    /// </summary>
    public bool ClassicIsDroppedDown { get; set; } = false;

    /// <summary>
    /// Gets or sets whether ClipMate Classic window is tacked (pinned) in dropped-down state.
    /// </summary>
    public bool ClassicIsTacked { get; set; } = false;

    /// <summary>
    /// Gets or sets the saved window state for Classic window (when invoked from hotkey).
    /// </summary>
    public WindowStateConfiguration ClassicWindowHotkey { get; set; } = new();

    /// <summary>
    /// Gets or sets the saved window state for Classic window (when invoked from taskbar).
    /// </summary>
    public WindowStateConfiguration ClassicWindowTaskbar { get; set; } = new();

    /// <summary>
    /// Gets or sets the height of the preview in the Classic window when it is dropped down.
    /// </summary>
    public double ClassicPreviewHeight { get; set; } = 130;

    /// <summary>
    /// Gets or sets whether the preview in the Classic window shows the text editor's toolbar.
    /// </summary>
    public bool ClassicShowsEditorToolbar { get; set; }

    /// <summary>
    /// Gets or sets whether Classic shows its second clip list.
    /// </summary>
    public bool ClassicSecondListIsOpen { get; set; }

    /// <summary>
    /// Gets or sets the key of the Database of the collection the second clip list is tacked to.
    /// </summary>
    public string ClassicSecondListDatabase { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the ID of the collection the second clip list is tacked to. Empty before the list was first opened.
    /// </summary>
    public string ClassicSecondListCollection { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how much of the room for Classic's two clip lists the second one takes, from 0 to 1.
    /// </summary>
    public double ClassicSecondListShare { get; set; } = 0.5;

    /// <summary>
    /// Gets or sets the saved window state for Explorer window.
    /// </summary>
    public WindowStateConfiguration ExplorerWindow { get; set; } = new();

    /// <summary>
    /// Gets or sets what the user changed on Explorer's toolbars, as DevExpress's XML. Empty when nothing was changed.
    /// </summary>
    public string ExplorerToolbar { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets what the user changed on Classic's toolbars, as DevExpress's XML. Empty when nothing was changed.
    /// </summary>
    public string ClassicToolbar { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets whether to capture existing clipboard on startup.
    /// </summary>
    public bool CaptureExistingClipboard { get; set; } = true;

    /// <summary>
    /// Gets or sets the delay (in milliseconds) after copy operation.
    /// </summary>
    public int DelayAfterCopy { get; set; } = 999;

    /// <summary>
    /// Gets or sets whether to show hints/tooltips.
    /// </summary>
    public bool ShowHint { get; set; } = true;

    /// <summary>
    /// Gets or sets the backup interval in days for all databases.
    /// 0 or 9999 means never backup automatically.
    /// </summary>
    public int BackupIntervalDays { get; set; } = 7;

    /// <summary>
    /// Gets or sets the number of seconds to auto-confirm the backup dialog.
    /// 0 means auto-confirm is disabled.
    /// </summary>
    public int AutoConfirmBackupSeconds { get; set; } = 0;

    /// <summary>
    /// Gets or sets whether ClipMate closes its databases once a day, at <see cref="SetOfflineDailyAt" />, so backup and
    /// other disk tools can read the files (ClipMate 7's Set Offline Daily). They open again the next time ClipMate uses them.
    /// </summary>
    public bool SetOfflineDaily { get; set; }

    /// <summary>
    /// Gets or sets the time of day ClipMate closes its databases when <see cref="SetOfflineDaily" /> is on.
    /// 12:01 AM by default, as in ClipMate 7.
    /// </summary>
    public TimeSpan SetOfflineDailyAt { get; set; } = new(0, 1, 0);

    /// <summary>
    /// Gets or sets the hint hide pause duration (in milliseconds).
    /// </summary>
    public int HintHidePause { get; set; } = 4500;

    /// <summary>
    /// Gets or sets the language/locale.
    /// </summary>
    public string Language { get; set; } = "English";

    /// <summary>
    /// Gets or sets the logging level.
    /// Valid values: Trace, Debug, Information, Warning, Error, Critical, None.
    /// Default is Information.
    /// </summary>
    public LogLevel LogLevel { get; set; } = LogLevel.Information;

    /// <summary>
    /// Gets or sets whether the application has been registered (licensed).
    /// </summary>
    public bool IsRegistered { get; set; } = false;

    // ==================== Advanced Tab Settings ====================

    /// <summary>
    /// Gets or sets the startup delay in seconds.
    /// Causes ClipMate to pause before initializing to prevent conflicts with other applications.
    /// </summary>
    public int StartupDelaySeconds { get; set; } = 0;

    /// <summary>
    /// Gets or sets how long, in milliseconds, ClipMate waits after the clipboard changes before reading it. Each
    /// further change restarts the wait, so a program that adds its formats one at a time is captured once; 0 reads
    /// at once.
    /// </summary>
    public int DelayOnClipboardUpdateMs { get; set; } = 250;

    /// <summary>
    /// Gets or sets the settle time in milliseconds: a capture that would start within this long of the previous
    /// one is dropped.
    /// </summary>
    public int SettleTimeMs { get; set; } = 100;

    /// <summary>
    /// The capture delay saved by versions before 3, read only so <see cref="ConfigurationUpgrader" /> can carry it
    /// over to <see cref="DelayOnClipboardUpdateMs" />.
    /// </summary>
    [TomlInclude]
    [TomlPropertyName("capture_delay_ms")]
    [TomlIgnore(Condition = TomlIgnoreCondition.WhenWriting)]
    internal int? LegacyCaptureDelayMs { get; set; }

    /// <summary>
    /// Gets or sets whether the ALT key is required for collection tree drag/drop.
    /// Prevents unintended re-arrangement of collections.
    /// </summary>
    public bool AltKeyRequiredForDragDrop { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to pay attention to the clipboard viewer ignore flag.
    /// When enabled, ClipMate ignores updates from programs that request to be ignored.
    /// </summary>
    public bool PayAttentionToClipboardIgnoreFlag { get; set; } = true;

    /// <summary>
    /// Gets or sets whether Application Profiles decide which Formats are captured. When off, every Format is captured.
    /// </summary>
    public bool ApplicationProfilesEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets whether cached database writes are enabled.
    /// For performance, database updates are cached. Disable only if experiencing data loss from crashes.
    /// </summary>
    public bool EnableCachedDatabaseWrites { get; set; } = true;

    /// <summary>
    /// Gets or sets whether Move/Copy buttons should re-use the last selected target collection.
    /// </summary>
    public bool ReuseLastSelectedMoveTarget { get; set; } = false;

    /// <summary>
    /// Gets or sets the PowerPaste delay (in milliseconds): how long after a paste the next clip goes up. Until then a
    /// program reading again gets the pasted clip, so the 250 ms default (ClipMate 7: 100) covers Word and Excel, which
    /// read again 126 ms and 168 ms after pasting.
    /// </summary>
    public int PowerPasteDelay { get; set; } = 250;

    /// <summary>
    /// Gets or sets whether PowerPaste shield is enabled: only a paste by the program in the foreground moves the sequence
    /// on, and programs in the background reading the clipboard get nothing (ADR-0008). When off, every read moves it on,
    /// as in ClipMate 7. A saved power_paste_hide_from_other_programs, from before Shield did this, is ignored.
    /// </summary>
    public bool PowerPasteShield { get; set; } = true;

    /// <summary>
    /// Gets or sets the PowerPaste delimiter characters.
    /// </summary>
    public string PowerPasteDelimiter { get; set; } = @",.;:\n\t";

    /// <summary>
    /// Gets or sets whether to trim items during PowerPaste.
    /// </summary>
    public bool PowerPasteTrim { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to include delimiter in PowerPaste.
    /// </summary>
    public bool PowerPasteIncludeDelimiter { get; set; } = false;

    /// <summary>
    /// Gets or sets whether PowerPaste should loop.
    /// </summary>
    public bool PowerPasteLoop { get; set; } = false;

    /// <summary>
    /// Gets or sets whether PowerPaste should explode (split) items.
    /// </summary>
    public bool PowerPasteExplode { get; set; } = false;

    /// <summary>
    /// Gets or sets the last PowerPaste direction used (for persistence across sessions).
    /// Valid values: "Up", "Down", or null/empty for default.
    /// </summary>
    public string? PowerPasteLastDirection { get; set; }

    /// <summary>
    /// Gets or sets whether the Outbound Filter is on: clips go on the clipboard with only their plain text, or their
    /// image when they have no text (ClipMate 7's OBFilter).
    /// </summary>
    public bool OutboundFilter { get; set; }

    /// <summary>
    /// Gets or sets when the Outbound Filter cleanses a copy made in another program: right after it is captured, or when
    /// ClipMate loses focus (ClipMate 7's OBFilterActive71; Passive by default, as there).
    /// </summary>
    public OutboundFilterMode OutboundFilterMode { get; set; } = OutboundFilterMode.Passive;

    /// <summary>
    /// Gets or sets the Source Applications whose clips the Outbound Filter leaves whole, by program name without
    /// ".exe", ignoring case (ClipMate 7's FilterExclusionList). Explorer by default, so files can still be copied.
    /// </summary>
    public List<string> OutboundFilterExclusions { get; set; } = ["EXPLORER"];

    /// <summary>
    /// Gets or sets how timestamps should be displayed in the UI.
    /// True = show in local timezone, False = show in original captured timezone with offset.
    /// </summary>
    public bool ShowTimestampsInLocalTime { get; set; } = true;

    // ==================== Sound Configuration ====================

    /// <summary>
    /// Gets or sets the sound configuration for various clipboard and paste events.
    /// </summary>
    public SoundConfiguration Sound { get; set; } = new();

    // ==================== General Tab Settings ====================

    /// <summary>
    /// Gets or sets whether to load the Classic view at startup.
    /// </summary>
    public bool LoadClassicAtStartup { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to prepare Explorer in the background at startup, so it opens at once from the tray. Off saves memory.
    /// </summary>
    public bool LoadExplorerAtStartup { get; set; } = true;

    /// <summary>
    /// Gets or sets which view to show initially when ClipMate starts.
    /// </summary>
    public InitialShowMode InitialShowMode { get; set; } = InitialShowMode.Explorer;

    /// <summary>
    /// Gets or sets whether ClipMate should start automatically when Windows starts.
    /// </summary>
    public bool StartWithWindows { get; set; } = false;

    /// <summary>
    /// Gets or sets whether to confirm when deleting items from "safe" collections.
    /// </summary>
    public bool ConfirmDeletionFromSafeCollections { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to automatically check for updates.
    /// </summary>
    public bool CheckUpdatesAutomatically { get; set; } = false;

    /// <summary>
    /// Gets or sets the interval (in days) between automatic update checks.
    /// </summary>
    public int UpdateCheckIntervalDays { get; set; } = 5;

    /// <summary>
    /// Gets or sets the last date/time when an update check was performed.
    /// Used internally to track update check intervals.
    /// </summary>
    public DateTime? LastUpdateCheckDate { get; set; }

    /// <summary>
    /// Gets or sets whether to sort collections alphabetically.
    /// </summary>
    public bool SortCollectionsAlphabetically { get; set; } = false;

    /// <summary>
    /// Gets or sets the sort key Resequence Sort Keys last started with.
    /// </summary>
    public int ResequenceStart { get; set; } = 10_000;

    /// <summary>
    /// Gets or sets what Resequence Sort Keys last added from one clip to the next. A negative step keeps the first clip on top
    /// in the usual order, highest sort key first.
    /// </summary>
    public int ResequenceStep { get; set; } = -10;

    /// <summary>
    /// Gets or sets whether the mouse wheel selects the previous or next clip instead of scrolling the clip list.
    /// Holding Ctrl or Shift does the other of the two.
    /// </summary>
    public bool MousewheelSelectsClip { get; set; } = false;

    /// <summary>
    /// Gets or sets what Select Collection does, from the toolbar button, the View menu or F8.
    /// </summary>
    public CollectionIconClickBehavior CollectionIconClickBehavior { get; set; } = CollectionIconClickBehavior.MenuAppears;

    /// <summary>
    /// Gets or sets the layout mode for the Explorer view.
    /// </summary>
    public ExplorerLayoutMode ExplorerLayout { get; set; } = ExplorerLayoutMode.FullWidthEditor;

    /// <summary>
    /// Gets or sets whether Explorer's clip list shows thumbnails instead of rows.
    /// </summary>
    public bool ExplorerShowsThumbnails { get; set; }

    // ==================== Capturing Tab Settings ====================

    /// <summary>
    /// Gets or sets whether auto-capture is enabled when the application starts.
    /// When false, clipboard monitoring must be manually enabled.
    /// </summary>
    public bool EnableAutoCaptureAtStartup { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to capture the existing clipboard content when starting auto-capture.
    /// When true, the current clipboard content is captured as the first clip.
    /// </summary>
    public bool CaptureExistingClipboardAtStartup { get; set; } = true;

    /// <summary>
    /// Gets or sets whether a captured file list (CF_HDROP) with no text of its own becomes a Text clip.
    /// When true, the clip's text is the list of paths and it keeps the file list, so pasting offers both
    /// and the target picks (Explorer pastes the files, an editor pastes the paths), as with ClipMate 7's
    /// AutoParseHDROP. When false, it stays a Files clip that pastes only as files; its paths are still
    /// stored for searching and Edit > Convert File Pointer To Text.
    /// </summary>
    public bool AutoExpandHdropFilePointers { get; set; } = true;

    /// <summary>
    /// Gets or sets the default value for AcceptClipsFromClipboard when creating new collections.
    /// When true, newly created collections will automatically receive clipboard captures.
    /// </summary>
    public bool DefaultAcceptClipsFromClipboard { get; set; } = true;

    /// <summary>
    /// Gets or sets the separator string to use when appending clips together.
    /// Supports escape sequences: \n (newline), \t (tab), \r (carriage return).
    /// Empty string is allowed for direct concatenation.
    /// </summary>
    public string AppendSeparatorString { get; set; } = "\r\n";

    /// <summary>
    /// Gets or sets whether to strip trailing line breaks when appending clips.
    /// When true, removes \r\n, \n, or \r from the end of each clip before appending.
    /// On for new installations (see <see cref="CreateForNewInstallation" />). It is off here, so that a settings file
    /// from before this setting existed keeps appending as it did.
    /// </summary>
    public bool StripTrailingLineBreak { get; set; }

    // ==================== Editor Tab Settings ====================

    /// <summary>
    /// Gets or sets whether binary view is enabled in the clip viewer.
    /// </summary>
    public bool EnableBinaryView { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to automatically change clip titles to reflect manual edits.
    /// </summary>
    public bool AutoChangeClipTitles { get; set; } = false;

    /// <summary>
    /// Gets or sets the default editor view type to show when displaying clips.
    /// </summary>
    public EditorViewType DefaultEditorView { get; set; } = EditorViewType.Text;

    /// <summary>
    /// Gets or sets how the Bitmap and Picture tabs show an image: scaled to fit, at actual size with scroll bars, or
    /// stretched to fill. Chosen on those tabs (ClipMate 7's <c>BmpScroll</c>, default Scale).
    /// </summary>
    public ImageViewMode ImageViewMode { get; set; } = ImageViewMode.Scale;

    // ==================== QuickPaste Tab Settings ====================

    /// <summary>
    /// Gets or sets whether auto-targeting is enabled for QuickPaste.
    /// When enabled, ClipMate automatically detects the target application for pasting.
    /// </summary>
    public bool QuickPasteAutoTargetingEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets whether pressing ENTER on a clip triggers QuickPaste.
    /// </summary>
    public bool QuickPastePasteOnEnter { get; set; } = true;

    /// <summary>
    /// Gets or sets whether double-clicking a clip triggers QuickPaste.
    /// </summary>
    public bool QuickPastePasteOnDoubleClick { get; set; } = true;

    /// <summary>
    /// Gets or sets whether QuickPaste's GoBack button is on: focus returns to ClipMate after pasting (ClipMate 7's
    /// <c>QPGoBack</c>, off by default). While it's on, Auto-Hide windows stay up when ClipMate loses focus.
    /// </summary>
    public bool QuickPasteGoBack { get; set; }

    /// <summary>
    /// Gets or sets the list of good program/class combinations for auto-targeting.
    /// Format: PROCESSNAME:CLASSNAME (e.g., "FIREFOX:MOZILLAUIWINDOWCLASS")
    /// </summary>
    public List<string> QuickPasteGoodTargets { get; set; } =
    [
        "FIREFOX:MOZILLAUIWINDOWCLASS",
        "IEXPLORE:IEFRAME",
        "EXPLORER:CABINETWCLASS",
        "WINWORD:OPUSAPP",
        ":MSWINPUB",
        "DEVENV:WNDCLASS_DESKED_GSK",
        "OUTLOOK:RCTRL_NOTEWND32",
        ":PP12FRAMECLASS",
        ":FRONTPAGEEXPLORERWINDOW40",
        ":XLMAIN",
        ":TFRMHELPMAN",
        "EXCEL:XLMAIN",
        "MSPUB:MSWINPUB",
        "POWERPNT:PP12FRAMECLASS",
    ];

    /// <summary>
    /// Gets or sets the list of bad program/class combinations to exclude from auto-targeting.
    /// Format: PROCESSNAME:CLASSNAME or PROCESSNAME: (exclude entire application)
    /// </summary>
    public List<string> QuickPasteBadTargets { get; set; } =
    [
        "CLIPMATE:",
        "EXPLORER:SHELL_TRAYWND",
        "EXPLORER:NOTIFYICONOVERFLOWWINDOW",
        "POWERPNT:PROPERTIES",
        "WINWORD:MSOCOMMANDBARPOPUP",
        "WINWORD:MSOCOMMANDBARSHADOW",
        ":MSCTFIME_UI",
        ":OFFICETOOLTIP",
        "IEXPLORE:AUTO-SUGGEST_DROPDOWN",
        ":MSOCOMMANDBARSHADOW",
        ":MSOCOMMANDBARPOPUP",
        ":#43",
        "HELPMAN:TFRMTOPIC",
        ":GDI+_HOOK_WINDOW_CLASS",
        "CTFMON:",
    ];

    /// <summary>
    /// Gets or sets the window titles that are never a Paste Target, whatever their program/class.
    /// A title matches when it starts with an entry, ignoring case.
    /// </summary>
    public List<string> QuickPasteBadTitles { get; set; } =
    [
        "INTELLIFORMPROXY",
        "DEFAULT IME",
    ];

    /// <summary>
    /// Gets or sets the list of QuickPaste formatting strings.
    /// These define how keystrokes are sent to target applications during paste operations.
    /// </summary>
    public List<QuickPasteFormattingString> QuickPasteFormattingStrings { get; set; } =
    [
        new()
        {
            Title = "Paste Ctrl+V",
            Preamble = "",
            PasteKeystrokes = "^v",
            Postamble = "",
            TitleTrigger = "*",
        },
        new()
        {
            Title = "Paste Shift+Ins",
            Preamble = "",
            PasteKeystrokes = "~{INSERT}",
            Postamble = "",
            TitleTrigger = "",
        },
        new()
        {
            Title = "Paste Edit Menu",
            Preamble = "",
            PasteKeystrokes = "@e#PAUSE#p",
            Postamble = "",
            TitleTrigger = "",
        },
        new()
        {
            Title = "Paste + ENTER",
            Preamble = "",
            PasteKeystrokes = "^v",
            Postamble = "{ENTER}",
            TitleTrigger = "",
        },
        new()
        {
            Title = "Paste + TAB",
            Preamble = "",
            PasteKeystrokes = "^v",
            Postamble = "{TAB}",
            TitleTrigger = "",
        },
        new()
        {
            Title = "Paste + Time",
            Preamble = "",
            PasteKeystrokes = "^v",
            Postamble = "{ENTER}Captured At: #DATE# #TIME#",
            TitleTrigger = "",
        },
        new()
        {
            Title = "Current Date_Time",
            Preamble = "The Date_Time Is:",
            PasteKeystrokes = "",
            Postamble = "#CURRENTDATE# #CURRENTTIME#",
            TitleTrigger = "",
        },
        new()
        {
            Title = "Clip + URL",
            Preamble = "",
            PasteKeystrokes = "^v",
            Postamble = "{ENTER}#URL#",
            TitleTrigger = "",
        },
        new()
        {
            Title = "Title, Clip, URL",
            Preamble = "#TITLE#:{ENTER}",
            PasteKeystrokes = "@e p",
            Postamble = "{ENTER}URL:#URL#{ENTER}",
            TitleTrigger = "",
        },
        new()
        {
            Title = "Sequence + Paste",
            Preamble = "Item Nbr: #SEQUENCE#{TAB}",
            PasteKeystrokes = "^v",
            Postamble = "",
            TitleTrigger = "",
        },
    ];

    /// <summary>
    /// Gets or sets whether to use all HTML content in clip (including headers).
    /// </summary>
    public bool HtmlUseAllHtmlInClip { get; set; } = false;

    /// <summary>
    /// Gets or sets whether to delete/strip scripts from HTML content for security.
    /// </summary>
    public bool HtmlDeleteScripts { get; set; } = true;

    /// <summary>
    /// Gets or sets the Markdown flavor used by the Markdown viewer tab.
    /// </summary>
    public MarkdownFlavor MarkdownFlavor { get; set; } = MarkdownFlavor.GitHub;

    /// <summary>
    /// Gets or sets whether HTML comments are removed when converting to Markdown.
    /// </summary>
    public bool MarkdownRemoveComments { get; set; } = true;

    /// <summary>
    /// Gets or sets whether links whose text matches the URL are emitted as bare URLs in Markdown.
    /// </summary>
    public bool MarkdownSmartHref { get; set; } = true;

    /// <summary>
    /// Gets or sets whether the Markdown viewer shows the rendered preview instead of the source.
    /// </summary>
    public bool MarkdownShowPreview { get; set; } = false;

    /// <summary>
    /// The preferences ClipMate starts with when there are no saved settings.
    /// </summary>
    public static PreferencesConfiguration CreateForNewInstallation() => new() { StripTrailingLineBreak = true };
}
