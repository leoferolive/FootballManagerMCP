using System.Globalization;
using System.Text.RegularExpressions;

namespace FootballManager.Application.Services;

/// <summary>
/// The numbers inside the game's value text for a player ("40K € - 55K €", "7,76M € - 9,21M €", "10m R$ - 25m R$", "0 €", "165.000 R$"). The game gives
/// no raw number for a player's value, only this text, in the user's currency: the numbers read here are in THAT currency (not pounds), and a range gives a
/// low and a high end (ends joined by a hyphen, en dash or em dash, spaced or not). Suffixes: K, k, m and mil are thousands (a pt-PT display writes "m"
/// for mil), M is millions, B billions. SCOPE: verified for a pt-PT display only; another language's display can write the same suffix with another meaning
/// (an English "£1.5m" is 1.5 million, which this reads as 1.5 thousand). Text it can't read with certainty gives null, never a guess: an unknown suffix
/// ("10 mi", "1,2 bi"), an ambiguous "1,500M", or any text left in a range.
/// </summary>
internal static partial class PlayerPrice
{
    public static (double Min, double Max)? ParseRange(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var ends = DashPattern().Split(text.Trim());
        var numbers = ends.Select(ParseAmount).ToList();

        if (numbers.Count is 0 or > 2 || numbers.Any(n => n is null))
        {
            return null;
        }

        var low = numbers[0]!.Value;
        var high = numbers[^1]!.Value;
        return (Math.Min(low, high), Math.Max(low, high));
    }

    private static double? ParseAmount(string end)
    {
        var match = AmountPattern().Match(end);

        if (!match.Success)
        {
            return null;
        }

        var digits = match.Groups["n"].Value;
        var word = match.Groups["w"].Value;

        // A word right after the number is a suffix unless it is a currency prefix ("R$"); one we don't know is not read.
        var multiplier = 1d;

        if (word.Length > 0 && match.Groups["c"].Value != "$")
        {
            multiplier = word switch
            {
                "M" => 1e6,
                "B" => 1e9,
                "K" or "k" or "m" or "mil" => 1e3,
                _ => double.NaN
            };

            if (double.IsNaN(multiplier))
            {
                return null;
            }
        }

        var hasSuffix = multiplier != 1d;
        string plain;

        if (GroupedPattern().IsMatch(digits))
        {
            // "1.500m" and "165.000" use the dot as thousands separator; "1,500M" is either, so it isn't read.
            if (hasSuffix && digits.Contains(',', StringComparison.Ordinal) && !digits.Contains('.', StringComparison.Ordinal))
            {
                return null;
            }

            plain = digits.Replace(".", string.Empty, StringComparison.Ordinal).Replace(",", string.Empty, StringComparison.Ordinal);
        }
        else
        {
            plain = digits.Replace(',', '.');
        }

        return double.TryParse(plain, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value * multiplier : null;
    }

    [GeneratedRegex(@"\s*[-\u2013\u2014]\s*", RegexOptions.CultureInvariant)]
    private static partial Regex DashPattern();

    [GeneratedRegex(@"^\D*?(?<n>\d[\d.,]*)\s*(?<w>[A-Za-z]+)?(?<c>\$)?", RegexOptions.CultureInvariant)]
    private static partial Regex AmountPattern();

    [GeneratedRegex(@"^\d{1,3}([.,]\d{3})+$", RegexOptions.CultureInvariant)]
    private static partial Regex GroupedPattern();
}
