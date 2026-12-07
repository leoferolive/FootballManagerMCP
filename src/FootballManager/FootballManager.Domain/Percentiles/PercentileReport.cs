using FootballManager.Domain.Players;

namespace FootballManager.Domain.Percentiles;

/// <summary>Players ranked in each stat against the players of their position group in a competition.</summary>
public class PercentileReport
{
    /// <summary>The competition of the first pool (see <see cref="Pools"/>); each player's own is on him.</summary>
    public required string Competition { get; set; }

    /// <summary>The game's date the peers' numbers were read on (yyyy-MM-dd); null when the game didn't say.</summary>
    public string? Date { get; set; }

    /// <summary>Whether the competition's squads were read for this request (false: kept from an earlier one on the same date).</summary>
    public bool FromCache { get; set; }

    public int Teams { get; set; }

    /// <summary>Every player read in the competition, whatever his position or minutes.</summary>
    public int PlayersRead { get; set; }

    public int MinMinutes { get; set; }

    /// <summary>
    /// The peer pools used, in the order they were first needed: the competition asked for or the user's league, and, when none
    /// was asked for, the league of each player the user's league doesn't hold (percentiles of different pools aren't comparable).
    /// </summary>
    public List<PercentilePool> Pools { get; set; } = [];

    public List<PlayerPercentiles> Players { get; set; } = [];

    /// <summary>Ids asked for that no pool holds (his league couldn't be found or read, or the competition asked for doesn't have him).</summary>
    public List<int> NotFound { get; set; } = [];

    public List<string> Warnings { get; set; } = [];
}

/// <summary>One pool of peers: a competition's clubs, as many as could be read.</summary>
public class PercentilePool
{
    public required string Competition { get; set; }
    public int Teams { get; set; }

    /// <summary>Clubs whose squads were read (or kept from the same game date); under Teams when the game didn't answer for some.</summary>
    public int ClubsRead { get; set; }

    public int PlayersRead { get; set; }

    /// <summary>Whether no club had to be read for this request (all kept from an earlier one on the same date).</summary>
    public bool FromCache { get; set; }
}

public class PlayerPercentiles
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public string? Team { get; set; }

    /// <summary>The competition whose clubs' players he was ranked against (his league, when none was asked for).</summary>
    public string? Competition { get; set; }

    /// <summary>The group he was compared in.</summary>
    public PositionGroup? PositionGroup { get; set; }

    /// <summary>Every group he can play, for asking again with another.</summary>
    public List<PositionGroup> PositionGroups { get; set; } = [];

    public int Minutes { get; set; }
    public bool? Detailed { get; set; }

    /// <summary>Players who can play the group with at least the minimum minutes, him included.</summary>
    public int Peers { get; set; }

    public List<PercentileMetric> Metrics { get; set; } = [];

    /// <summary>Stats asked for that he has no number for (the game didn't track them, or a goalkeeper's on an outfield player).</summary>
    public List<string> Unavailable { get; set; } = [];

    /// <summary>Why he has no percentiles at all (too few minutes, no position), when he hasn't.</summary>
    public string? Excluded { get; set; }

    /// <summary>A caution on how far the percentiles can be trusted (a small group).</summary>
    public string? Note { get; set; }
}

public class PercentileMetric
{
    public required string Key { get; set; }

    /// <summary>The stat group, or "composite".</summary>
    public required string Group { get; set; }

    public double Value { get; set; }

    /// <summary>0-100, higher is better (already flipped for a stat where less is better); null when too few peers have the stat.</summary>
    public double? Percentile { get; set; }

    /// <summary>The median of the peers' values and his own, in the stat's own unit.</summary>
    public double Median { get; set; }

    /// <summary>Values of the stat: the peers' that have one, and his own.</summary>
    public int N { get; set; }

    public bool LowerIsBetter { get; set; }

    /// <summary>Fewer than 10 values (the player's own included): the percentile is rough.</summary>
    public bool Rough { get; set; }

    /// <summary>Every value of the stat is the same (a league the game doesn't track in detail gives zeros): it says nothing about him.</summary>
    public bool AllEqual { get; set; }
}
