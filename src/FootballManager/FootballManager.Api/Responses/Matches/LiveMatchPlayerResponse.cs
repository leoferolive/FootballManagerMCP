namespace FootballManager.Api.Responses.Matches;

public class LiveMatchPlayerResponse
{
    public required string Name { get; set; }
    public int SquadNumber { get; set; }

    /// <summary>OnPitch, Bench (not on yet), SubbedOff or SentOff.</summary>
    public required string Status { get; set; }

    /// <summary>FM's abbreviation of the slot he holds or last held ("DCL", "AMR"...); left out on the bench.</summary>
    public string? Position { get; set; }

    /// <summary>
    /// Only sent when the position isn't the game's own: "lastSeen" (a player of the user's side who left, whose position the game zeroes:
    /// the position an earlier read of this server saw him in on the pitch, in possession, at positionSeenMinute; unknown for one who left
    /// before the first read), "slotOfSubstitute" (a player of the user's side who left, whose position the
    /// game zeroes: deduced from the substitute holding his slot; wrong if that substitute changed position since) or "uncertain"
    /// (no position, and it could not be deduced).
    /// </summary>
    public string? PositionFrom { get; set; }

    /// <summary>The match minute he was last seen in the position, sent only with positionFrom "lastSeen".</summary>
    public int? PositionSeenMinute { get; set; }

    /// <summary>Only sent when true.</summary>
    public bool? IsCaptain { get; set; }

    /// <summary>0-100, falling as the match goes on.</summary>
    public int? Condition { get; set; }

    public int? Sharpness { get; set; }

    /// <summary>The match rating so far; left out until he has played.</summary>
    public double? Rating { get; set; }

    /// <summary>Left out when none.</summary>
    public int? Goals { get; set; }

    /// <summary>Left out when none.</summary>
    public int? Assists { get; set; }

    /// <summary>Only sent when true.</summary>
    public bool? YellowCard { get; set; }

    /// <summary>Only sent when true.</summary>
    public bool? RedCard { get; set; }

    /// <summary>When a substitute came on.</summary>
    public int? MinuteOn { get; set; }

    /// <summary>When he left the pitch, substituted or injured.</summary>
    public int? MinuteOff { get; set; }

    /// <summary>Left out for a substitute still on the bench.</summary>
    public LiveMatchStatsResponse? Stats { get; set; }
}
