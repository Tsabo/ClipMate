using System.Collections.ObjectModel;
using System.Drawing.Text;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for the Fonts options tab (ClipMate 7's Font/Language page): the ClipList font and the font of every
/// other control. Each is either the default or a chosen font and size.
/// </summary>
public sealed partial class FontsOptionsViewModel : ObservableObject
{
    /// <summary>Size, in points, a font starts at when one is first chosen.</summary>
    public const int DefaultSize = 9;

    private const string _defaultFont = "Segoe UI";
    private readonly IConfigurationService _configurationService;

    [ObservableProperty]
    private string _clipListFontFamily = _defaultFont;

    // int, as the other options tabs' size boxes: the SpinEdit's decimal value doesn't convert back to a double
    [ObservableProperty]
    private int _clipListFontSize = DefaultSize;

    [ObservableProperty]
    private string _controlsFontFamily = _defaultFont;

    [ObservableProperty]
    private int _controlsFontSize = DefaultSize;

    [ObservableProperty]
    private bool _useClipListFont;

    [ObservableProperty]
    private bool _useControlsFont;

    public FontsOptionsViewModel(IConfigurationService configurationService)
        : this(configurationService, LoadInstalledFonts())
    {
    }

    internal FontsOptionsViewModel(IConfigurationService configurationService, IEnumerable<string> installedFonts)
    {
        _configurationService = configurationService ?? throw new ArgumentNullException(nameof(configurationService));
        foreach (var item in installedFonts)
            AvailableFonts.Add(item);
    }

    /// <summary>
    /// Gets the fonts installed on this PC.
    /// </summary>
    public ObservableCollection<string> AvailableFonts { get; } = [];

    public void LoadAsync()
    {
        var appearance = _configurationService.Configuration.Appearance;

        UseClipListFont = !string.IsNullOrWhiteSpace(appearance.ClipListFontFamily);
        ClipListFontFamily = UseClipListFont ? appearance.ClipListFontFamily : _defaultFont;
        ClipListFontSize = appearance.ClipListFontSize > 0 ? (int)Math.Round(appearance.ClipListFontSize) : DefaultSize;

        UseControlsFont = !string.IsNullOrWhiteSpace(appearance.ControlsFontFamily);
        ControlsFontFamily = UseControlsFont ? appearance.ControlsFontFamily : _defaultFont;
        ControlsFontSize = appearance.ControlsFontSize > 0 ? (int)Math.Round(appearance.ControlsFontSize) : DefaultSize;
    }

    public void SaveAsync()
    {
        var appearance = _configurationService.Configuration.Appearance;

        appearance.ClipListFontFamily = UseClipListFont ? ClipListFontFamily : string.Empty;
        appearance.ClipListFontSize = ClipListFontSize;
        appearance.ControlsFontFamily = UseControlsFont ? ControlsFontFamily : string.Empty;
        appearance.ControlsFontSize = ControlsFontSize;
    }

    private static List<string> LoadInstalledFonts()
    {
        using var fonts = new InstalledFontCollection();

        return fonts.Families.Select(p => p.Name).OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
