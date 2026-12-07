using FootballManager.Domain.Players;

namespace FootballManager.Api.Responses.Percentiles;

public class PercentileReportResponse
{
    /// <summary>The competition whose clubs' players are the peers (of the first pool; each player's own is his competition).</summary>
    public required string Competition { get; set; }

    /// <summary>The game's date (yyyy-MM-dd) the peers' numbers were read on.</summary>
    public string? Date { get; set; }

    /// <summary>True when the clubs were not read again: the pool was kept from an earlier request on the same game date.</summary>
    public bool FromCache { get; set; }

    /// <summary>Teams, players read and fromCache above describe the first pool only: see pools.</summary>
    public int Teams { get; set; }

    /// <summary>Every player read in the competition, whatever his position or minutes.</summary>
    public int PlayersRead { get; set; }

    public int MinMinutes { get; set; }

    /// <summary>
    /// Every peer pool used: the competition asked for, or the league of each player (the user's league for his own players),
    /// with the clubs read of its teams. Percentiles of different pools aren't comparable.
    /// </summary>
    public List<PercentilePoolResponse> Pools { get; set; } = [];

    public List<PlayerPercentilesResponse> Players { get; set; } = [];

    /// <summary>Ids asked for that no pool holds (his league couldn't be found or read, or the competition asked for doesn't have him).</summary>
    public List<int>? NotFound { get; set; }

    public List<string>? Warnings { get; set; }
}

public class PercentilePoolResponse
{
    public required string Competition { get; set; }
    public int Teams { get; set; }

    /// <summary>Clubs whose squads are among the peers; under teams when the game didn't answer for some.</summary>
    public int ClubsRead { get; set; }

    public int PlayersRead { get; set; }

    /// <summary>True when no club was read again for this request.</summary>
    public bool FromCache { get; set; }
}

public class PlayerPercentilesResponse
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public string? Team { get; set; }

    /// <summary>The competition whose clubs' players he was ranked against: his own league when no competition was asked for.</summary>
    public string? Competition { get; set; }

    /// <summary>The group he was ranked in: the one asked for, else the default of his groups (CB before FB, DM before CM, AM before W).</summary>
    public PositionGroup? PositionGroup { get; set; }

    /// <summary>Every group he can play, for asking again with another.</summary>
    public List<PositionGroup> PositionGroups { get; set; } = [];

    public int Minutes { get; set; }
    public bool? Detailed { get; set; }

    /// <summary>Players who can play the group with enough minutes, him included.</summary>
    public int Peers { get; set; }

    public List<PercentileMetricResponse>? Metrics { get; set; }

    /// <summary>Stats asked for that he has no number for.</summary>
    public List<string>? Unavailable { get; set; }

    /// <summary>Why he has no percentiles at all.</summary>
    public string? Excluded { get; set; }

    /// <summary>A caution on how far the percentiles can be trusted.</summary>
    public string? Note { get; set; }
}

public class PercentileMetricResponse
{
    public required string Key { get; set; }

    /// <summary>The stat's group (shooting, defending, ...), or "composite".</summary>
    public required string Group { get; set; }

    public double Value { get; set; }

    /// <summary>0-100, higher is always better (flipped where less is better); absent when fewer than 5 values stand behind it.</summary>
    public double? Percentile { get; set; }

    /// <summary>The median of the peers' values and his own, in the stat's own unit.</summary>
    public double Median { get; set; }

    /// <summary>Values of the stat: the peers' that have one, and his own.</summary>
    public int N { get; set; }

    /// <summary>Present (true) for a stat where less is better, which the percentile has already flipped.</summary>
    public bool? LowerIsBetter { get; set; }

    /// <summary>Present (true) when fewer than 10 values stand behind the percentile.</summary>
    public bool? Rough { get; set; }
}
