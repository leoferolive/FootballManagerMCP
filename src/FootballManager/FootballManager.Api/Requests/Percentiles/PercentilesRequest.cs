namespace FootballManager.Api.Requests.Percentiles;

public class PercentilesRequest
{
    /// <summary>FM ids of the players to rank (repeat the parameter), 1 to 10.</summary>
    public List<int> Players { get; set; } = [];

    /// <summary>The competition whose clubs are the peers, named as get_team's teams list it; the user's league when left out.</summary>
    public string? Competition { get; set; }

    /// <summary>GK, CB, FB, DM, CM, AM, W or ST; the first group each player is listed in when left out.</summary>
    public string? PositionGroup { get; set; }

    /// <summary>Season minutes the player and his peers need (0 to 5000); 900 when left out.</summary>
    public int? MinMinutes { get; set; }

    /// <summary>Stat keys ("pressuresCompletedPer90", "defending.interceptionsPer90") or composites to rank (repeat the parameter), at most 30; the group's default set when left out.</summary>
    public List<string>? Metrics { get; set; }

    /// <summary>Add the group's composites to the default stats.</summary>
    public bool Composites { get; set; }
}
