using System.IO;
using ClipMate.Core.Models;
using DataFormats = System.Windows.DataFormats;
using IDataObject = System.Windows.IDataObject;

namespace ClipMate.App.Helpers;

/// <summary>
/// Offers a clip's Formats to the programs it is dragged into.
/// </summary>
public static class ClipDragFormats
{
    /// <summary>
    /// Adds <paramref name="formats" /> to what a drag offers.
    /// </summary>
    public static void AddTo(IDataObject data, IReadOnlyList<ClipboardFormatData> formats)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(formats);

        foreach (var item in formats)
            data.SetData(DataFormats.GetDataFormat((int)item.FormatId).Name, new MemoryStream(item.Data), false);
    }

    /// <summary>
    /// Whether <paramref name="data" /> offers files. A program that is allowed to move them would take the files away from
    /// where they are.
    /// </summary>
    public static bool HasFiles(IDataObject data) => data?.GetDataPresent(DataFormats.FileDrop, false) == true;
}
