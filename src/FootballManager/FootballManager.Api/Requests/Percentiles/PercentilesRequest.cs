namespace FootballManager.Api.Requests.Percentiles;

public class PercentilesRequest
{
    /// <summary>FM ids of the players to rank (repeat the parameter), 1 to 10.</summary>
    public List<int> Players { get; set; } = [];

    /// <summary>The competition whose clubs are the peers, named as get_team's teams list it; the user's league when left out.</summary>
    public string? Competition { get; set; }

    /// <summary>GK, CB, FB, DM, CM, AM, W or ST; when left out, each player's default of the groups he can play (CB before FB, DM before CM, AM before W).</summary>
    public string? PositionGroup { get; set; }

    /// <summary>Season minutes the player and his peers need (0 to 5000); 900 when left out.</summary>
    public int? MinMinutes { get; set; }

    /// <summary>Stat keys ("pressuresCompletedPer90", "defending.interceptionsPer90") or composites to rank (repeat the parameter), at most 30; the group's default set when left out.</summary>
    public List<string>? Metrics { get; set; }

    /// <summary>Add the group's composites to the default stats.</summary>
    public bool Composites { get; set; }

    /// <summary>Read the clubs again even when they were read on this game date (after a match was played or a save was reloaded on the same date).</summary>
    public bool Refresh { get; set; }

    /// <summary>A squad of the user's club the players are in (key, id or name, as GET squad takes it): for a youth or reserve player. He is ranked against the peers of the user's league (or competition) with a warning; the first team when left out.</summary>
    public string? Squad { get; set; }
}
