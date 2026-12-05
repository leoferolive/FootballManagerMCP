using System.Globalization;
using System.Text.RegularExpressions;

namespace FootballManager.Infrastructure.Mappings;

// Numbers the game writes inside text such as "63 jogadores" or "1.234 players".
internal static partial class DisplayNumbers
{
    // The first number in the text. A thousands separator (dot, comma, apostrophe, right quote, space, no-break,
    // thin or narrow no-break space) counts only when exactly three digits follow it and no further digit does, so "1.234" is 1234 but
    // decimals such as "1.5"
    // or "2,5" are read as 1 and 2, as before. A lone "1.500" or "1,500" is ambiguous and is read as 1500. ASCII digits
    // only: [0-9], as \d would also match other scripts' digits, which int.Parse can't read.
    [GeneratedRegex(@"^[^0-9]*([0-9]{1,3}(?:[.,'\u2019\u00A0\u2009\u202F ][0-9]{3})+(?![0-9])|[0-9]+)")]
    private static partial Regex First();

    public static int? Leading(string? text)
    {
        if (First().Match(text ?? string.Empty) is not { Success: true } match)
        {
            return null;
        }

        var digits = new string(match.Groups[1].Value.Where(char.IsAsciiDigit).ToArray());
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
    }
}
