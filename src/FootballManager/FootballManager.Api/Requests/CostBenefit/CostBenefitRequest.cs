namespace FootballManager.Api.Requests.CostBenefit;

public class CostBenefitRequest
{
    /// <summary>FM ids of squad players to include (repeat the parameter); the whole squad when left out.</summary>
    public List<int>? Players { get; set; }

    /// <summary>The competition whose clubs are the peers, as for percentiles; the user's league when left out.</summary>
    public string? Competition { get; set; }

    /// <summary>GK, CB, FB, DM, CM, AM, W or ST; each player's default group when left out.</summary>
    public string? PositionGroup { get; set; }

    /// <summary>Season minutes needed (0 to 5000); 900 when left out.</summary>
    public int? MinMinutes { get; set; }

    /// <summary>Stat keys or composites whose percentiles are averaged (repeat the parameter), as for percentiles; the group's default set when left out.</summary>
    public List<string>? Metrics { get; set; }

    /// <summary>Another squad of the user's club (key, id or name, as GET squad takes it); the first team when left out. Its players are ranked against the peers of the user's league (or competition), with a warning.</summary>
    public string? Squad { get; set; }
}
