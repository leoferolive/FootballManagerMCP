using FootballManager.Domain.Players;

namespace FootballManager.Domain.Percentiles;

/// <summary>
/// The players of a competition's clubs who can play a position group, with their value and percentile in each stat (the
/// same ones <see cref="PercentileReport"/> gives) and their contract. For other services (the replacement audit), which
/// pick candidates from it; not a tool's answer by itself.
/// </summary>
public class PeerMetrics
{
    public required string Competition { get; set; }

    /// <summary>The game's date the numbers were read on (yyyy-MM-dd); null when the game didn't say.</summary>
    public string? Date { get; set; }

    public int Teams { get; set; }

    /// <summary>Clubs whose squads were read (or kept from the same game date).</summary>
    public int ClubsRead { get; set; }

    /// <summary>Every player read in the competition, whatever his position or minutes.</summary>
    public int PlayersRead { get; set; }

    public bool FromCache { get; set; }

    public int MinMinutes { get; set; }
    public PositionGroup PositionGroup { get; set; }

    /// <summary>The stats of <see cref="PeerMetricsPlayer.Values"/> and <see cref="PeerMetricsPlayer.Percentiles"/>, in this order.</summary>
    public List<PeerMetricInfo> Metrics { get; set; } = [];

    /// <summary>The players who can play the group with the minutes asked, the reference excluded.</summary>
    public List<PeerMetricsPlayer> Players { get; set; } = [];

    /// <summary>The player the audit is about (his numbers ranked among the same peers), when one was given.</summary>
    public PeerMetricsPlayer? Reference { get; set; }

    public List<string> Warnings { get; set; } = [];
}

public class PeerMetricInfo
{
    public required string Key { get; set; }
    public required string Group { get; set; }
    public bool LowerIsBetter { get; set; }

    /// <summary>Every peer has the same value (a league the game doesn't track in detail): it says nothing.</summary>
    public bool AllEqual { get; set; }
}

public class PeerMetricsPlayer
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }
    public string? Team { get; set; }
    public int TeamId { get; set; }
    public int Minutes { get; set; }
    public bool? Detailed { get; set; }

    /// <summary>His value in each of <see cref="PeerMetrics.Metrics"/> (null where the game has none for him).</summary>
    public List<double?> Values { get; set; } = [];

    /// <summary>His percentile in each stat (0-100, higher is better); null where he has no value or too few peers have one.</summary>
    public List<double?> Percentiles { get; set; } = [];

    /// <summary>The plain mean of his percentiles over the stats that say something (not AllEqual); null when he has none.</summary>
    public double? PerformanceScore { get; set; }

    /// <summary>His contract, with the wage his club pays; null when not read.</summary>
    public PlayerContract? Contract { get; set; }

    /// <summary>True when the wage his club pays was pending or rejected: no wage is then unknown, not N/D.</summary>
    public bool ClubWageUnanswered { get; set; }
}
