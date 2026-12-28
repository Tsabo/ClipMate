using System.Globalization;
using System.Text;
using ClipMate.Data.Legacy.Dbisam;

namespace ClipMate.Data.Legacy.ClipMate7;

/// <summary>
/// Finds the encoding of ClipMate 7's ANSI text. A clip's plain text and automatic title are in the ANSI code page of the
/// language it was copied in, which CLIP.LOCALE holds. Text typed in ClipMate 7 (custom titles, collection titles,
/// nicknames) is in the PC's own ANSI code page.
/// </summary>
/// <param name="computerEncoding">The PC's ANSI encoding, or null to ask Windows.</param>
internal sealed class ClipMate7CodePage(Encoding? computerEncoding = null)
{
    // Code page numbers up to 2 stand for a system default (ANSI, OEM, Mac) rather than a real code page
    private const int _lastPlaceholderCodePage = 2;

    /// <summary>
    /// The ANSI encoding of this PC: the Windows language for non-Unicode programs, not the display language. Windows-1252
    /// when Windows has no such code page (its UTF-8 option is on).
    /// </summary>
    public Encoding Computer { get; } = computerEncoding ?? CodePagesEncodingProvider.Instance.GetEncoding(0) ?? DbisamTable.Ansi;

    /// <summary>
    /// The ANSI encoding for a CLIP.LOCALE value, or <see cref="Computer" /> when the locale is missing, unknown or has no
    /// ANSI code page.
    /// </summary>
    /// <param name="locale">The Windows locale identifier (LCID), e.g. 1026 for Bulgarian.</param>
    public Encoding ForLocale(int? locale)
    {
        if (locale is not > 0)
            return Computer;

        try
        {
            var codePage = CultureInfo.GetCultureInfo(locale.Value).TextInfo.ANSICodePage;
            return codePage <= _lastPlaceholderCodePage
                ? Computer
                : CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Computer;
        }
        catch (CultureNotFoundException)
        {
            return Computer;
        }
    }
}
