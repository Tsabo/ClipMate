using System.Globalization;
using System.Text;

namespace ClipMate.Core.Helpers;

/// <summary>
/// The fields a printed page footer can hold: <c>{Page}</c>, <c>{Pages}</c>, <c>{Date}</c> and <c>{Time}</c>, in any case.
/// Anything else in the footer prints as written.
/// </summary>
public static class PrintFooterFields
{
    /// <summary>
    /// The page number.
    /// </summary>
    public const string Page = "{Page}";

    /// <summary>
    /// The number of pages printed.
    /// </summary>
    public const string Pages = "{Pages}";

    /// <summary>
    /// The date of printing, short form.
    /// </summary>
    public const string Date = "{Date}";

    /// <summary>
    /// The time of printing, short form.
    /// </summary>
    public const string Time = "{Time}";

    /// <summary>
    /// Turns <paramref name="footer" /> into a composite format string for a page number field, where <c>{0}</c> is the
    /// page number and <c>{1}</c> the page count: the date and time are filled in now, and every other brace is escaped.
    /// </summary>
    /// <param name="footer">The footer, as the user wrote it.</param>
    /// <param name="printedAt">When the clips are printed.</param>
    /// <param name="culture">The culture the date and time are written in.</param>
    public static string ToPageNumberFormat(string footer, DateTime printedAt, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(footer);
        ArgumentNullException.ThrowIfNull(culture);

        var format = new StringBuilder(footer.Length + 16);
        var position = 0;

        while (position < footer.Length)
        {
            var field = FieldAt(footer, position);
            if (field != null)
            {
                format.Append(FieldValue(field, printedAt, culture));
                position += field.Length;
                continue;
            }

            var character = footer[position++];
            format.Append(character is '{' or '}' ? new string(character, 2) : character.ToString());
        }

        return format.ToString();
    }

    private static string? FieldAt(string footer, int position)
    {
        foreach (var field in (string[])[Page, Pages, Date, Time])
        {
            if (string.Compare(footer, position, field, 0, field.Length, StringComparison.OrdinalIgnoreCase) == 0)
                return field;
        }

        return null;
    }

    private static string FieldValue(string field, DateTime printedAt, CultureInfo culture)
    {
        if (field.Equals(Page, StringComparison.OrdinalIgnoreCase))
            return "{0}";

        if (field.Equals(Pages, StringComparison.OrdinalIgnoreCase))
            return "{1}";

        var value = field.Equals(Date, StringComparison.OrdinalIgnoreCase)
            ? printedAt.ToString("d", culture)
            : printedAt.ToString("t", culture);

        return value.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);
    }
}
