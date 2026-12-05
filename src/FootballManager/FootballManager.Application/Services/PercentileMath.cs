namespace FootballManager.Application.Services;

internal static class PercentileMath
{
    private const double Tolerance = 1e-9;

    /// <summary>
    /// Where <paramref name="value"/> stands among <paramref name="values"/> (which hold it), 0-100: the share of them it
    /// beats, with each tie counting half (so a value tied with everyone is 50, and the best of 20 is 97.5). When less is
    /// better, a lower number beats a higher one.
    /// </summary>
    public static double Rank(IReadOnlyList<double> values, double value, bool lowerIsBetter)
    {
        double beaten = 0;

        foreach (var other in values)
        {
            if (Math.Abs(other - value) <= Tolerance)
            {
                beaten += 0.5;
            }
            else if (lowerIsBetter ? other > value : other < value)
            {
                beaten += 1;
            }
        }

        return beaten / values.Count * 100;
    }

    public static double Median(IReadOnlyList<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
