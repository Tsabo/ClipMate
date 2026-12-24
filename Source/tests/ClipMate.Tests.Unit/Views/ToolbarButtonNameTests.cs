using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace ClipMate.Tests.Unit.Views;

/// <summary>
/// A saved toolbar layout refers to buttons by name, so each needs a fixed one of its own that outlives its caption.
/// </summary>
public class ToolbarButtonNameTests
{
    private static readonly XName _nameAttribute = XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml");

    [Test]
    [Arguments("ExplorerWindow.xaml")]
    [Arguments("ClassicWindow.xaml")]
    public async Task ToolbarButtons_AllHaveTheirOwnName(string file)
    {
        // Arrange
        var bars = Bars(file);

        // Act
        var names = bars.Where(p => (string?)p.Attribute("IsMainMenu") != "True")
            .SelectMany(p => p.Elements())
            .Where(p => p.Name.LocalName.EndsWith("Item", StringComparison.Ordinal))
            .Select(p => (string?)p.Attribute(_nameAttribute) ?? $"no name: {(string?)p.Attribute("Content")}")
            .ToList();

        // Assert
        await Assert.That(names).IsNotEmpty();
        await Assert.That(names.Where(p => p.StartsWith("no name", StringComparison.Ordinal))).IsEmpty();
        await Assert.That(names).HasDistinctItems();
    }

    [Test]
    [Arguments("ExplorerWindow.xaml")]
    [Arguments("ClassicWindow.xaml")]
    public async Task Bars_AreNamedAndCannotBeDeleted(string file)
    {
        // Act
        var bars = Bars(file);

        // Assert
        await Assert.That(bars.Count).IsEqualTo(2);
        await Assert.That(bars.All(p => p.Attribute(_nameAttribute) != null && (string?)p.Attribute("AllowRemove") == "False")).IsTrue();
    }

    private static List<XElement> Bars(string file, [CallerFilePath] string path = "") =>
        XDocument.Load(Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "..", "src", "ClipMate.App", file))
            .Descendants().Where(p => p.Name.LocalName == "Bar").ToList();
}
