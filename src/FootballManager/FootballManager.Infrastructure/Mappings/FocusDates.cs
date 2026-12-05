using System.Text.RegularExpressions;

namespace FootballManager.Infrastructure.Mappings;

// A recruitment focus's creation date as a real date. The focus record has no date property of its own (its schema
// holds only display strings), and the short string follows the game's language and region: "8/7/2028" is 8 July in
// a pt-PT game but 7 August in a US one, and the game doesn't say which order it used. Guessing an order is how a
// wrong answer to "which focus is oldest" happens, so the date is read only when the game's own text settles it:
//  - a part above 12 can only be the day;
//  - the long string ("Started on 8 Jul 2028") spells the month as a word, so the one number in it that isn't the
//    year is the day, whatever the language, and it says which of the short string's two parts is the day.
// Anything those leave open reads as null, and the short string is still returned beside it as the game wrote it.
internal static partial class FocusDates
{
    private const int YearDigits = 4;
    private const int MonthsInYear = 12;

    [GeneratedRegex(@"\d+")]
    private static partial Regex Numbers();

    public static DateOnly? Parse(string? shortText, string? longText)
    {
        if (string.IsNullOrWhiteSpace(shortText))
        {
            return null;
        }

        var parts = Numbers().Matches(shortText).Select(match => match.Value).ToList();
        if (parts.Count != 3)
        {
            return null;
        }

        // A year first ("2028/07/08", as the East Asian and Hungarian formats write it) is always followed by the month.
        if (parts[0].Length == YearDigits)
        {
            return Build(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]));
        }

        if (parts[2].Length != YearDigits)
        {
            return null;
        }

        var year = int.Parse(parts[2]);
        var first = int.Parse(parts[0]);
        var second = int.Parse(parts[1]);

        if (first == second)
        {
            return Build(year, first, second);
        }

        var firstIsDay = IsDay(first, second, longText);
        return firstIsDay switch
        {
            true => Build(year, second, first),
            false => Build(year, first, second),
            null => null
        };
    }

    // True when the first part is the day, false when the second is, null when nothing settles it.
    private static bool? IsDay(int first, int second, string? longText)
    {
        // Only one of the two can be a month, so a part above 12 is the day.
        if (first > MonthsInYear && second <= MonthsInYear)
        {
            return true;
        }

        if (second > MonthsInYear && first <= MonthsInYear)
        {
            return false;
        }

        // The long text's day, taken from the numbers that aren't the year.
        var days = Numbers().Matches(longText ?? string.Empty)
            .Where(match => match.Value.Length < YearDigits)
            .Select(match => int.Parse(match.Value))
            .ToList();
        if (days.Count != 1)
        {
            return null;
        }

        if (days[0] == first)
        {
            return true;
        }

        return days[0] == second ? false : null;
    }

    private static DateOnly? Build(int year, int month, int day)
    {
        if (year < 1 || month is < 1 or > MonthsInYear || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return null;
        }

        return new DateOnly(year, month, day);
    }
}
