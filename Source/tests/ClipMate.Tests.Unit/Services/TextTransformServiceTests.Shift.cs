namespace ClipMate.Tests.Unit.Services;

public partial class TextTransformServiceTests
{
    #region Shift Left / Shift Right Tests

    [Test]
    public async Task ShiftRight_AddsASpaceToEachLine()
    {
        // Arrange
        var input = "one\r\n  two\r\n\r\nthree";

        // Act
        var result = _service.ShiftRight(input);

        // Assert
        await Assert.That(result).IsEqualTo(" one\r\n   two\r\n \r\n three");
    }

    [Test]
    public async Task ShiftRight_TextEndingInALineBreak_LeavesNothingAfterIt()
    {
        // Act
        var result = _service.ShiftRight("one\ntwo\n");

        // Assert
        await Assert.That(result).IsEqualTo(" one\n two\n");
    }

    [Test]
    public async Task ShiftLeft_RemovesOneLeadingSpaceFromEachLine()
    {
        // Arrange
        var input = "  one\r\n two\r\nthree\r\n\tfour";

        // Act
        var result = _service.ShiftLeft(input);

        // Assert
        await Assert.That(result).IsEqualTo(" one\r\ntwo\r\nthree\r\nfour");
    }

    [Test]
    public async Task ShiftLeft_AnyCharacter_RemovesTheFirstCharacterOfEachLine()
    {
        // Arrange
        var input = ">> quoted\n>> reply\n\nend";

        // Act
        var result = _service.ShiftLeft(input, anyCharacter: true);

        // Assert
        await Assert.That(result).IsEqualTo("> quoted\n> reply\n\nnd");
    }

    [Test]
    public async Task ShiftLeft_ThenShiftRight_GivesBackIndentedText()
    {
        // Arrange
        var input = " one\n two";

        // Act
        var result = _service.ShiftRight(_service.ShiftLeft(input));

        // Assert
        await Assert.That(result).IsEqualTo(input);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task Shift_EmptyText_ReturnsEmpty(string? input)
    {
        await Assert.That(_service.ShiftLeft(input)).IsEqualTo(string.Empty);
        await Assert.That(_service.ShiftRight(input)).IsEqualTo(string.Empty);
    }

    #endregion
}
