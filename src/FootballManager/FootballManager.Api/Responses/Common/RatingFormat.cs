namespace FootballManager.Api.Responses.Common;

/// <summary>
/// Whether the response being written uses typed numeric ratings (query numericRatings=true) instead of the game's
/// text. Set per request by <see cref="Extensions.NumericRatingsQuery"/> and read by <see cref="RatingResponseConverter"/>
/// while the body is serialized, in the same async flow; false everywhere else.
/// </summary>
public static class RatingFormat
{
    private static readonly AsyncLocal<bool> NumericFlag = new();

    public static bool Numeric => NumericFlag.Value;

    /// <summary>Switches the format for the current async flow until the returned scope is disposed.</summary>
    public static IDisposable Use(bool numeric)
    {
        var previous = NumericFlag.Value;
        NumericFlag.Value = numeric;
        return new Scope(previous);
    }

    private sealed class Scope(bool previous) : IDisposable
    {
        public void Dispose() => NumericFlag.Value = previous;
    }
}
