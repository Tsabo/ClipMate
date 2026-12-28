using System.Globalization;
using System.Runtime.InteropServices;
using ClipMate.Data.Legacy.ClipMate7;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// Tests for finding the code page of ClipMate 7's ANSI text.
/// </summary>
public class ClipMate7CodePageTests
{
    private const int _utf8 = 65001;
    private const int _western = 1252;

    [DllImport("kernel32.dll")]
    private static extern int GetACP();

    [Test]
    public async Task Computer_NoEncodingGiven_IsTheWindowsAnsiCodePageWhateverTheDisplayLanguage()
    {
        // Arrange: a display language whose code page is not this PC's
        var windowsCodePage = GetACP();
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(windowsCodePage == 1251 ? "el-GR" : "bg-BG");
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture;

        // Act
        var encoding = new ClipMate7CodePage().Computer;

        // Assert
        await Assert.That(encoding.CodePage).IsEqualTo(windowsCodePage == _utf8 ? _western : windowsCodePage);
    }
}
