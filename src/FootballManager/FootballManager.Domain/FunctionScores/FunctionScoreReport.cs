namespace FootballManager.Domain.FunctionScores;

/// <summary>
/// Players scored for a profile the caller gave (weights per metric, attribute or rating), against a pool of players. The server holds
/// no profile of its own: every weight comes from the caller.
/// </summary>
public class FunctionScoreReport
{
    /// <summary>The pool the values were normalised against: league, search, shortlist, recommendations, squad or players.</summary>
    public required string Pool { get; set; }

    /// <summary>For the league pool (and the players' own leagues): the competition(s) read.</summary>
    public string? Competition { get; set; }

    /// <summary>The game's date (yyyy-MM-dd) the pool's numbers were read on, when the game says.</summary>
    public string? Date { get; set; }

    /// <summary>percentile, minmax, zscore or cap.</summary>
    public required string Normalization { get; set; }

    /// <summary>Season minutes a player needs to be scored and to count in the pool.</summary>
    public int MinMinutes { get; set; }

    /// <summary>Players read into the pool, whoever they are.</summary>
    public int PoolRead { get; set; }

    /// <summary>Players the values were normalised over: the ones with the minutes (and the position group asked for).</summary>
    public int PoolSize { get; set; }

    public string? PositionGroup { get; set; }

    /// <summary>The profile as it was read: each key as the catalogue names it, its kind, weight and (for cap) ceiling.</summary>
    public List<FunctionScoreProfileEntry> Profile { get; set; } = [];

    /// <summary>Best first; players that couldn't be scored (excluded, or no value at all) last, with their reason.</summary>
    public List<FunctionScorePlayer> Players { get; set; } = [];

    /// <summary>How many players were scored in all; more than <see cref="Players"/> when the limit cut the ranking short.</summary>
    public int Scored { get; set; }

    /// <summary>Ids asked for that the pool doesn't hold.</summary>
    public List<int> NotFound { get; set; } = [];

    public List<string> Warnings { get; set; } = [];

    /// <summary>Set for format table or csv: the players as rows of the columns asked for (the report's Players are then left empty).</summary>
    public PlayerTable? Table { get; set; }
}

public class FunctionScoreProfileEntry
{
    /// <summary>The catalogue's name; a sum of metrics is "a+b".</summary>
    public required string Key { get; set; }

    /// <summary>metric, attribute or rating.</summary>
    public required string Kind { get; set; }

    public double Weight { get; set; }

    /// <summary>True when less is better: the value is flipped before it counts.</summary>
    public bool LowerIsBetter { get; set; }

    /// <summary>For the cap normalisation: the value that scores the full mark.</summary>
    public double? Cap { get; set; }

    /// <summary>For the cap normalisation: the value that scores zero.</summary>
    public double? Floor { get; set; }
}

public class FunctionScorePlayer
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }
    public string? Club { get; set; }
    public int Minutes { get; set; }

    /// <summary>1 for the best score; players tied share a rank. Null when not scored.</summary>
    public int? Rank { get; set; }

    /// <summary>0-100: the sum of weight x normalised value over the weights present, divided by those weights. Null when not scored.</summary>
    public double? Score { get; set; }

    /// <summary>The share of the profile's weight that had a value (1 = every component); the score is of the rest when under 1.</summary>
    public double Coverage { get; set; }

    /// <summary>True when an attribute counted by the middle of the range the scouting still shows.</summary>
    public bool Estimated { get; set; }

    public List<FunctionScoreComponent> Components { get; set; } = [];

    /// <summary>Profile keys with no value for him: they don't count as zero, the weights present are renormalised.</summary>
    public List<string> Missing { get; set; } = [];

    /// <summary>Why he isn't scored.</summary>
    public string? Excluded { get; set; }
}

public class FunctionScoreComponent
{
    public required string Key { get; set; }
    public double Weight { get; set; }

    /// <summary>His value: per 90 or percentage for a stat, 1-20 for an attribute (the middle of a range), the average rating for rating.</summary>
    public double? Raw { get; set; }

    /// <summary>0-1, higher always better (flipped where less is better); null when it couldn't be worked out.</summary>
    public double? Normalized { get; set; }

    /// <summary>For zscore: his z-score against the pool (sign flipped where less is better).</summary>
    public double? Z { get; set; }

    /// <summary>True when the value is the middle of an attribute's range.</summary>
    public bool Estimated { get; set; }

    /// <summary>Why the component has no value, when it hasn't.</summary>
    public string? Note { get; set; }
}
