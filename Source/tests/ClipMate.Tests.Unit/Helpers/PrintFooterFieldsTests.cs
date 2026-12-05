using System.Globalization;
using ClipMate.Core.Helpers;
using ClipMate.Core.Models.Configuration;

namespace ClipMate.Tests.Unit.Helpers;

public class PrintFooterFieldsTests
{
    private static readonly CultureInfo _us = CultureInfo.GetCultureInfo("en-US");
    private static readonly DateTime _printedAt = new(2026, 12, 5, 14, 30, 0);

    [Test]
    public async Task ToPageNumberFormat_DefaultFooter_FillsInTheDateAndTimeAndLeavesThePageNumbers()
    {
        // Act
        var format = PrintFooterFields.ToPageNumberFormat(PrintConfiguration.DefaultFooterText, _printedAt, _us);

        // Assert
        await Assert.That(format).IsEqualTo("Report Printed at 2:30 PM  12/5/2026   {0} of {1}");
        await Assert.That(string.Format(_us, format, 2, 7)).IsEqualTo("Report Printed at 2:30 PM  12/5/2026   2 of 7");
    }

    [Test]
    public async Task ToPageNumberFormat_FieldsInAnyCase_AreFilledIn()
    {
        // Act
        var format = PrintFooterFields.ToPageNumberFormat("{page}/{PAGES} {date}", _printedAt, _us);

        // Assert
        await Assert.That(string.Format(_us, format, 1, 3)).IsEqualTo("1/3 12/5/2026");
    }

    [Test]
    public async Task ToPageNumberFormat_OtherBraces_PrintAsWritten()
    {
        // Act
        var format = PrintFooterFields.ToPageNumberFormat("{0} {Unknown} } { {Pa", _printedAt, _us);

        // Assert
        await Assert.That(string.Format(_us, format, 1, 3)).IsEqualTo("{0} {Unknown} } { {Pa");
    }

    [Test]
    public async Task ToPageNumberFormat_EmptyFooter_IsEmpty()
    {
        // Act & Assert
        await Assert.That(PrintFooterFields.ToPageNumberFormat(string.Empty, _printedAt, _us)).IsEmpty();
    }
}
