using ClipMate.Core.Helpers;
using ClipMate.Core.Models.Search;

namespace ClipMate.Tests.Unit.Helpers;

public class SearchWordsTests
{
    [Test]
    [Arguments("report", null, "report")]
    [Arguments("bulls, male cattle,,", "Bulls,herd", "bulls|male cattle|herd")]
    [Arguments("comp*", null, "comp")]
    [Arguments("in%voice%", null, "in|voice")]
    [Arguments("%", "*", "")]
    [Arguments(null, null, "")]
    public async Task From_TextAndTitle_GivesTheWordsWithoutWildcards(string? text, string? title, string expected)
    {
        // Act
        var words = SearchWords.From(new SearchFilters { TextContentQuery = text, TitleQuery = title, CreatorQuery = "Notepad" });

        // Assert
        await Assert.That(string.Join("|", words)).IsEqualTo(expected);
    }
}
