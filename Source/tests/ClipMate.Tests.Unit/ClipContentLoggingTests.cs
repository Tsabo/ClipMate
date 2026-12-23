using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ClipMate.Tests.Unit;

/// <summary>
/// The log file and the Event Log must not hold what a clip says: an encrypted clip's title or text would be readable
/// there, also when it was logged before the clip was encrypted. Log the clip's ID.
/// </summary>
public partial class ClipContentLoggingTests
{
    // Their titles are those of the settings being reset, and of other programs' windows
    private static readonly string[] _noClips = ["AdvancedOptionsViewModel.cs", "PasteTargetTracker.cs"];

    [Test]
    public async Task Sources_LogNoClipTitleOrText()
    {
        // Arrange: Source/tests/ClipMate.Tests.Unit/<this file>
        var sourceDirectory = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, "..", "..", "src"));
        var separator = Path.DirectorySeparatorChar;

        // Act
        var logged = Directory.EnumerateFiles(sourceDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{separator}obj{separator}") && !p.Contains($"{separator}bin{separator}"))
            .Where(p => !_noClips.Contains(Path.GetFileName(p)))
            .SelectMany(p => LogCall().Matches(File.ReadAllText(p))
                .Where(call => ClipContent().IsMatch(call.Value))
                .Select(call => $"{Path.GetRelativePath(sourceDirectory, p)}: {call.Value}"))
            .ToList();

        // Assert
        await Assert.That(logged).IsEmpty();
    }

    // A whole call: up to the first ");" that ends a line
    [GeneratedRegex(@"\.Log(Trace|Debug|Information|Warning|Error|Critical)\(.*?\);\s*$", RegexOptions.Singleline | RegexOptions.Multiline)]
    private static partial Regex LogCall();

    // A clip's title or content as an argument, but not its length or whether it has any
    [GeneratedRegex(@"\bDisplayTitle\b|\b(\w*clip|selectedItem|viewModel|item)\??\.Title\b|, (title|newTitle|currentTitle|macroText|character|e\.WebMessageAsJson)\s*[,)]|(?<!IsNullOrEmpty\([\w.]*)\b(TextContent|HtmlContent|RtfContent)\b(?!\??\.Length)",
        RegexOptions.IgnoreCase)]
    private static partial Regex ClipContent();

    private static string SourcePath([CallerFilePath] string path = "") => path;
}
