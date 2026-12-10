namespace FootballManager.Api.Responses.Players;

public class PlayerUsageResponse
{
    public int? Appearances { get; set; }
    public int Minutes { get; set; }

    /// <summary>False when the game tracked neither his running nor his possession: pressing, passing, physical and defending are then left out. Absent under 90 minutes.</summary>
    public bool? Detailed { get; set; }

    /// <summary>Kilometres run per 90 minutes; an outfield player under about 9 means the game tracked only part of his matches.</summary>
    public double? DistanceKmPer90 { get; set; }

    /// <summary>Appearances as a starter and from the bench: appearances is their sum.</summary>
    public int? StartingAppearances { get; set; }
    public int? SubAppearances { get; set; }

    /// <summary>Player-of-the-match awards this season.</summary>
    public int? PlayerOfTheMatchAwards { get; set; }

    /// <summary>The season's average match rating; absent without a rated match.</summary>
    public double? AverageRating { get; set; }

    /// <summary>Height in centimetres.</summary>
    public int? HeightCm { get; set; }
}
