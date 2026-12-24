using ClipMate.Core.Models;

namespace ClipMate.Tests.Unit.Services;

public partial class TextTransformServiceTests
{
    [Test]
    [Arguments(TextEncodingOperation.Base64Encode, "Héllo\r\n", "SMOpbGxvDQo=")]
    [Arguments(TextEncodingOperation.Base64Decode, "SMOpbGxvDQo=", "Héllo\r\n")]
    [Arguments(TextEncodingOperation.Base64Decode, " SMOp\r\nbGxvDQo", "Héllo\r\n")]
    [Arguments(TextEncodingOperation.Base64Decode, "Pz8_Pj4-", "???>>>")]
    [Arguments(TextEncodingOperation.Base64Decode, "Y2Fm6Q==", "café")]
    [Arguments(TextEncodingOperation.UrlEncode, "a b/é+1&c", "a%20b%2F%C3%A9%2B1%26c")]
    [Arguments(TextEncodingOperation.UrlDecode, "a%20b%2F%C3%A9%2B1+100%", "a b/é+1+100%")]
    public async Task ConvertEncoding_ConvertsTheText(TextEncodingOperation operation, string text, string expected)
    {
        // Act and assert
        await Assert.That(_service.ConvertEncoding(text, operation)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("not base64!")]
    [Arguments("abcde")]
    [Arguments("=")]
    [Arguments(" ")]
    [Arguments("iVBORw0KGgoAAAANSUhEUgAAAAEAAAAB")]
    public async Task ConvertEncoding_Base64DecodeOfSomethingElse_GivesNothing(string text)
    {
        // Act and assert
        await Assert.That(_service.ConvertEncoding(text, TextEncodingOperation.Base64Decode)).IsNull();
    }
}
