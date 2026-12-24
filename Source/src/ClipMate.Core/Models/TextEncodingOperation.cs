namespace ClipMate.Core.Models;

/// <summary>
/// What the editor's encoding tools do to text.
/// </summary>
public enum TextEncodingOperation
{
    /// <summary>
    /// Text to the Base64 of its UTF-8 bytes.
    /// </summary>
    Base64Encode,

    /// <summary>
    /// Base64 back to the text it was made from.
    /// </summary>
    Base64Decode,

    /// <summary>
    /// Every character that has a meaning in web addresses, or isn't plain ASCII, to %XX.
    /// </summary>
    UrlEncode,

    /// <summary>
    /// Every %XX back to its character.
    /// </summary>
    UrlDecode,
}
