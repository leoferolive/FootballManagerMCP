using System.Text.RegularExpressions;

namespace FootballManager.Infrastructure.Mappings;

// A recruitment focus's creation date as a real date. The focus record has no date property of its own (its schema
// holds only display strings), and the short string follows the game's language and region: "8/7/2028" is 8 July in
// a pt-PT game but 7 August in a US one, and the game doesn't say which order it used. Guessing an order is how a
// wrong answer to "which focus is oldest" happens, so the date is read only when the game's own text settles it:
//  - a part above 12 can only be the day;
//  - the long string ("Started on 8 Jul 2028") spells the month as a word, so when it holds the year once and one
//    other number, that number is the day, whatever the language, and it says which of the short string's two parts
//    is the day. A long string that holds anything else ("Started 7 days ago") proves nothing.
// Anything those leave open, or any text that isn't plain ASCII digits, reads as null, and the short string is still
// returned beside it as the game wrote it. This runs inside the mapping of a whole list, so it never throws.
internal static partial class FocusDates
{
    private const int YearDigits = 4;
    private const int MonthsInYear = 12;

    // ASCII digits only: \d would also match other scripts' digits, which int.Parse can't read.
    [GeneratedRegex("[0-9]+")]
    private static partial Regex Numbers();

    public static DateOnly? Parse(string? shortText, string? longText)
    {
        var parts = Digits(shortText);
        if (parts is not { Count: 3 })
        {
            return null;
        }

        var yearFirst = parts[0].Length == YearDigits;
        if (!yearFirst && parts[2].Length != YearDigits)
        {
            return null;
        }

        var year = yearFirst ? parts[0].Value : parts[2].Value;
        var numbers = yearFirst
            ? (First: parts[1].Value, Second: parts[2].Value)
            : (First: parts[0].Value, Second: parts[1].Value);
        var longDay = LongDay(longText, year);
        var hasLongText = !string.IsNullOrWhiteSpace(longText);

        int month;
        int day;
        if (yearFirst)
        {
            // A year first ("2028/07/08", as the East Asian and Hungarian formats write it) is followed by the month.
            (month, day) = numbers;
            if (hasLongText && longDay != day)
            {
                return null;
            }
        }
        else if (OrderOf(numbers.First, numbers.Second, longDay) is { } firstIsDay)
        {
            (month, day) = firstIsDay ? (numbers.Second, numbers.First) : (numbers.First, numbers.Second);
            if (longDay is not null && longDay != day)
            {
                return null;
            }
        }
        else
        {
            return null;
        }

        return Build(year, month, day);
    }

    // The numbers of a text as ASCII-digit runs of at most a year's length, or null when there are longer ones.
    private static List<(int Value, int Length)>? Digits(string? text)
    {
        var numbers = new List<(int Value, int Length)>();
        foreach (var match in Numbers().Matches(text ?? string.Empty).Select(match => match.Value))
        {
            if (match.Length > YearDigits || !int.TryParse(match, out var value))
            {
                return null;
            }

            numbers.Add((value, match.Length));
        }

        return numbers;
    }

    // The day in the long text: the one number that isn't the year, when the year is there exactly once.
    private static int? LongDay(string? longText, int year)
    {
        var numbers = Digits(longText);
        if (numbers is null)
        {
            return null;
        }

        var years = numbers.Count(number => number.Length == YearDigits && number.Value == year);
        var others = numbers.Where(number => number.Length != YearDigits).ToList();
        return years == 1 && numbers.Count == 2 && others.Count == 1 ? others[0].Value : null;
    }

    // True when the first part is the day, false when the second is, null when nothing settles it.
    private static bool? OrderOf(int first, int second, int? longDay)
    {
        if (first == second)
        {
            return true;
        }

        // Only one of the two can be a month, so a part above 12 is the day.
        if (first > MonthsInYear && second <= MonthsInYear)
        {
            return true;
        }

        if (second > MonthsInYear && first <= MonthsInYear)
        {
            return false;
        }

        if (longDay == first)
        {
            return true;
        }

        return longDay == second ? false : null;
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
