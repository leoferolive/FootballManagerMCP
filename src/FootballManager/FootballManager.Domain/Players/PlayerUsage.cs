namespace FootballManager.Domain.Players;

/// <summary>The minutes behind a player's per-90 numbers, and whether the game tracked him in detail.</summary>
public class PlayerUsage
{
    public int? Appearances { get; set; }
    public int Minutes { get; set; }

    /// <summary>
    /// Whether the game tracked his running and possession (distance ran or possession lost above 0). When it didn't,
    /// the stats that depend on that tracking are left out, since their zeroes would only mean "not recorded".
    /// Null for a player under the minimum minutes, who has no per-90 stats at all.
    /// </summary>
    public bool? Detailed { get; set; }

    /// <summary>Kilometres run per 90 minutes; a low figure for an outfield player means the game tracked only part of his matches.</summary>
    public double? DistanceKmPer90 { get; set; }

    /// <summary>Of the appearances, those as a starter and those from the bench (the game's "23 (4)").</summary>
    public int? StartingAppearances { get; set; }
    public int? SubAppearances { get; set; }

    /// <summary>Player-of-the-match awards this season, all competitive matches for the club.</summary>
    public int? PlayerOfTheMatchAwards { get; set; }

    /// <summary>The season's average match rating; null without rated matches.</summary>
    public double? AverageRating { get; set; }

    /// <summary>Height in centimetres.</summary>
    public int? HeightCm { get; set; }
}
