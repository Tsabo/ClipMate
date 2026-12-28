using System.IO;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace ClipMate.Tests.Unit.Controls;

/// <summary>
/// Ctrl+F in a clip list opens ClipMate's Search. The grid's own search panel opens on the same keys unless its view
/// turns it off, and then both appeared.
/// </summary>
public class ClipListSearchPanelTests
{
    [Test]
    public async Task ClipListViews_AllTurnOffTheGridsOwnSearchPanel()
    {
        // Arrange
        var path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, "..", "..", "..", "src", "ClipMate.App", "Controls", "ClipListControl.xaml"));

        // Act
        var views = XDocument.Load(path).Descendants()
            .Where(p => p.Name.LocalName is "TableView" or "CardView" or "TreeListView")
            .Select(p => (string?)p.Attribute("ShowSearchPanelMode"))
            .ToList();

        // Assert: the rows, the thumbnails and the shortcuts
        await Assert.That(views.Count).IsEqualTo(3);
        await Assert.That(views.All(p => p == "Never")).IsTrue();
    }

    private static string SourcePath([CallerFilePath] string path = "") => path;
}
