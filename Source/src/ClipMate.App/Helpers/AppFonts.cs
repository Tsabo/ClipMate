using System.Windows.Media;
using ClipMate.App.Controls;
using ClipMate.Core.Events;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.Messaging;
using Application = System.Windows.Application;
using Control = System.Windows.Controls.Control;
using FontFamily = System.Windows.Media.FontFamily;

namespace ClipMate.App.Helpers;

/// <summary>
/// Applies the fonts chosen on the Fonts options tab, as ClipMate 7's Font/Language page did: one font for the
/// ClipList and one for every other control. Each window gets the controls font, which its controls inherit, and each
/// ClipList grid gets the ClipList font. The clip editor and printing keep fonts of their own.
/// </summary>
public static class AppFonts
{
    private static IConfigurationService? _configurationService;

    /// <summary>
    /// Applies the fonts to every window as it loads, and again to all of them when the options are saved.
    /// </summary>
    public static void Initialize(IConfigurationService configurationService, IMessenger messenger)
    {
        _configurationService = configurationService;

        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => Apply((Window)sender)));

        messenger.Register<PreferencesChangedEvent>(typeof(AppFonts), (_, _) =>
        {
            var application = Application.Current;
            if (application == null)
                return;

            application.Dispatcher.BeginInvoke(() =>
            {
                foreach (Window window in application.Windows)
                    Apply(window);
            });
        });
    }

    /// <summary>
    /// Converts a size in points, as fonts are chosen, to WPF's device-independent units.
    /// </summary>
    public static double PointsToUnits(double points) => points * 96.0 / 72.0;

    /// <summary>
    /// Sets one element's font, or clears it so the element inherits again when no font is chosen.
    /// </summary>
    public static void SetFont(Control element, string? family, double sizeInPoints)
    {
        if (string.IsNullOrWhiteSpace(family))
        {
            element.ClearValue(Control.FontFamilyProperty);
            element.ClearValue(Control.FontSizeProperty);

            return;
        }

        element.FontFamily = new FontFamily(family);
        if (sizeInPoints > 0)
            element.FontSize = PointsToUnits(sizeInPoints);
        else
            element.ClearValue(Control.FontSizeProperty);
    }

    /// <summary>
    /// Applies the ClipList font to a ClipList's grids.
    /// </summary>
    public static void ApplyClipList(ClipListControl clipList)
    {
        if (_configurationService == null)
            return;

        var appearance = _configurationService.Configuration.Appearance;
        clipList.ApplyFont(appearance.ClipListFontFamily, appearance.ClipListFontSize);
    }

    private static void Apply(Window window)
    {
        if (_configurationService == null)
            return;

        var appearance = _configurationService.Configuration.Appearance;
        SetFont(window, appearance.ControlsFontFamily, appearance.ControlsFontSize);

        foreach (var clipList in FindClipLists(window))
            clipList.ApplyFont(appearance.ClipListFontFamily, appearance.ClipListFontSize);
    }

    private static IEnumerable<ClipListControl> FindClipLists(DependencyObject parent)
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is ClipListControl clipList)
            {
                yield return clipList;

                continue;
            }

            foreach (var item in FindClipLists(child))
                yield return item;
        }
    }
}
