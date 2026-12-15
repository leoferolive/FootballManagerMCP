using FootballManager.Domain.Replacements;

namespace FootballManager.Api.Requests.Replacements;

public class ReplacementsRequest
{
    /// <summary>FM id of the incumbent, a player of the user's squad (from get_squad).</summary>
    public int PlayerId { get; set; }

    /// <summary>Where candidates come from: League (default), Recommendations, Shortlist, Search or Squad (set by the squad parameter).</summary>
    public ReplacementSource? Source { get; set; }

    /// <summary>A squad of the user's club (key, id or name, as GET squad takes it) whose players are the candidates, e.g. the Sub-20; do not combine with source.</summary>
    public string? Squad { get; set; }

    /// <summary>For the league source: the competition whose clubs are read, as for percentiles; the user's league when left out.</summary>
    public string? Competition { get; set; }

    /// <summary>GK, CB, FB, DM, CM, AM, W or ST; the incumbent's default group when left out.</summary>
    public string? PositionGroup { get; set; }

    /// <summary>Season minutes a candidate needs (0 to 5000); 900 when left out.</summary>
    public int? MinMinutes { get; set; }

    /// <summary>Per-90 stat keys or composites compared (repeat the parameter), as for percentiles; the group's default set when left out.</summary>
    public List<string>? Metrics { get; set; }

    /// <summary>The share of the incumbent's production a candidate needs, in percent (50 to 150); 90 when left out.</summary>
    public double? MinProduction { get; set; }

    /// <summary>Candidates cost less than this times the incumbent's wage (0.1 to 2); 1 when left out.</summary>
    public double? MaxWageRatio { get; set; }

    /// <summary>Candidates are at most this old.</summary>
    public int? MaxAge { get; set; }

    /// <summary>Most candidates listed (1 to 30); 10 when left out.</summary>
    public int? Limit { get; set; }

    /// <summary>Also list qualified candidates whose cost is unknown (no ratio is given for them).</summary>
    public bool IncludeUnknownCost { get; set; }

    /// <summary>"production" (default) or "cost".</summary>
    public string? RankBy { get; set; }

    /// <summary>For a scouting source: most players read (10 to 200); 100 when left out.</summary>
    public int? CandidatesRead { get; set; }
}
