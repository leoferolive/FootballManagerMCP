using System.Globalization;
using System.Text.RegularExpressions;

namespace FootballManager.Application.Services;

/// <summary>
/// The numbers inside the game's value text for a player ("40K € - 55K €", "7,76M € - 9,21M €", "10m R$ - 25m R$", "0 €", "165.000 R$"). The game gives
/// no raw number for a player's value, only this text, in the user's currency: the numbers read here are in THAT currency (not pounds), and a range gives a
/// low and a high end. Suffixes: K, k, m and mil are thousands (a pt-PT display writes "m" for mil), M is millions, B billions.
/// </summary>
internal static partial class PlayerPrice
{
    public static (double Min, double Max)? ParseRange(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var ends = text.Split(" - ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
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
        var suffix = match.Groups["s"].Value;
        var multiplier = suffix switch
        {
            "" => 1d,
            "M" => 1e6,
            "B" or "b" => 1e9,
            _ => 1e3
        };

        // A separator group of exactly three digits ("165.000", "1,234,567") with no suffix is a thousands separator; otherwise a comma is the decimal point.
        var plain = suffix.Length == 0 && GroupedPattern().IsMatch(digits) ? digits.Replace(".", string.Empty, StringComparison.Ordinal).Replace(",", string.Empty, StringComparison.Ordinal) : digits.Replace(',', '.');

        return double.TryParse(plain, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value * multiplier : null;
    }

    [GeneratedRegex(@"^\D*?(?<n>\d[\d.,]*)\s*(?<s>mil|[KkMmBb])?(?![A-Za-z])", RegexOptions.CultureInvariant)]
    private static partial Regex AmountPattern();

    [GeneratedRegex(@"^\d{1,3}([.,]\d{3})+$", RegexOptions.CultureInvariant)]
    private static partial Regex GroupedPattern();
}
