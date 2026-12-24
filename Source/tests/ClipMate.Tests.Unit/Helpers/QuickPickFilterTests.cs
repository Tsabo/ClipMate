using ClipMate.App.Helpers;
using ClipMate.Core.Models;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// QuickPick filters the clip list by part of a title after "?", as in ClipMate 7 (manual, Lesson 6).
/// </summary>
public class QuickPickFilterTests
{
    [Test]
    [Arguments("a")]
    [Arguments(".")]
    [Arguments("")]
    [Arguments("\u001b")]
    public async Task Type_WhenOff_OnlyQuestionMarkStartsIt(string text)
    {
        // Arrange
        var filter = new QuickPickFilter();

        // Act
        var used = filter.Type(text);

        // Assert
        await Assert.That(used).IsFalse();
        await Assert.That(filter.IsActive).IsFalse();
    }

    [Test]
    [Arguments("John Smith", true)]
    [Arguments("Letter to JOHN", true)]
    [Arguments("Joan", false)]
    public async Task Matches_TextAnywhereInTitle_IgnoresCase(string title, bool expected)
    {
        // Arrange
        var filter = Typed("?john");

        // Act and assert
        await Assert.That(filter.Matches(new Clip { Title = title })).IsEqualTo(expected);
    }

    [Test]
    public async Task Matches_TextOnlyInContent_DoesNotMatch() =>
        await Assert.That(Typed("?john").Matches(new Clip { Title = "Letter", TextContent = "Dear John" })).IsFalse();

    [Test]
    [Arguments("?", 2)]
    [Arguments("?j", 1)]
    [Arguments("?jo", 0)]
    [Arguments("?john", 0)]
    public async Task CharactersNeeded_BelowMinimum_MatchesNothing(string text, int needed)
    {
        // Arrange
        var filter = Typed(text);

        // Act and assert
        await Assert.That(filter.CharactersNeeded).IsEqualTo(needed);
        await Assert.That(filter.Matches(new Clip { Title = "John" })).IsEqualTo(needed == 0);
    }

    [Test]
    [Arguments("?v1.5 (new), ok", "Release v1.5 (new), ok")]
    [Arguments("?why?", "Tell me why?")]
    public async Task Matches_PunctuationAndSpaces_ArePartOfTheText(string text, string title) =>
        await Assert.That(Typed(text).Matches(new Clip { Title = title })).IsTrue();

    [Test]
    public async Task Backspace_RemovingQuestionMark_Ends()
    {
        // Arrange
        var filter = Typed("?j");

        // Act
        filter.Backspace();
        var afterOne = filter.Text;
        filter.Backspace();

        // Assert
        await Assert.That(afterOne).IsEqualTo("?");
        await Assert.That(filter.IsActive).IsFalse();
    }

    [Test]
    public async Task Backspace_AfterEmoji_RemovesItWhole()
    {
        // Arrange
        var filter = new QuickPickFilter();
        filter.Type("?");
        filter.Type("😀");

        // Act
        filter.Backspace();

        // Assert
        await Assert.That(filter.Text).IsEqualTo("?");
    }

    [Test]
    [Arguments(false, false, false)]
    [Arguments(true, false, true)]
    [Arguments(false, true, true)]
    public async Task Matches_EncryptedClip_OnlyByATitleShown(bool isDecrypted, bool customTitle, bool expected)
    {
        // Arrange: a locked clip keeps its title encrypted, and the list shows "This clip is encrypted" in its place
        var clip = new Clip { Title = "John", Encrypted = true, IsDecrypted = isDecrypted, CustomTitle = customTitle };

        // Act and assert
        await Assert.That(Typed("?john").Matches(clip)).IsEqualTo(expected);
        await Assert.That(Typed("?encrypted").Matches(clip)).IsFalse();
    }

    private static QuickPickFilter Typed(string text)
    {
        var filter = new QuickPickFilter();
        foreach (var item in text)
            filter.Type(item.ToString());

        return filter;
    }
}
