namespace FootballManager.Api.Responses.Players;

public class PlayerUsageResponse
{
    public int? Appearances { get; set; }
    public int Minutes { get; set; }

    /// <summary>False when the game tracked neither his running nor his possession: pressing, passing, physical and defending are then left out. Absent under 90 minutes.</summary>
    public bool? Detailed { get; set; }

    /// <summary>Kilometres run per 90 minutes; an outfield player under about 9 means the game tracked only part of his matches.</summary>
    public double? DistanceKmPer90 { get; set; }
}
