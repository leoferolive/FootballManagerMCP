namespace FootballManager.Api.Responses.Common;

/// <summary>
/// A score or attribute as the game shows it: one value when exact, a range while knowledge is partial. How it is
/// written depends on the request (see <see cref="RatingFormat"/>; the converter is registered in Program.cs): by default as the game's text, "17" or "15-17"
/// (the contract since the first version); with numericRatings=true as a JSON number when exact, 17, and as
/// {"min":15,"max":17} when a range. A masked value isn't one of these: it is null (or absent), in both formats.
/// </summary>
public sealed class RatingResponse
{
    public int Min { get; set; }
    public int Max { get; set; }

    public bool IsExact => Min == Max;

    /// <summary>"17", or "15-17" for a range.</summary>
    public string Display => IsExact ? $"{Max}" : $"{Min}-{Max}";
}
