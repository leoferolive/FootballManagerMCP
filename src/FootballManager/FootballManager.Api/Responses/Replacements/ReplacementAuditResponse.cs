using FootballManager.Api.Responses.Common;
using FootballManager.Domain.Players;
using FootballManager.Domain.Replacements;

namespace FootballManager.Api.Responses.Replacements;

public class ReplacementAuditResponse
{
    /// <summary>The raw unit of every amount here is pounds sterling (wages per week), not the user's currency; costs are compared as ratios.</summary>
    public required string RawUnit { get; set; }

    /// <summary>How productionRatio, wageVsIncumbent, costConfidence and the ranking are worked out.</summary>
    public required string Method { get; set; }

    public ReplacementSource Source { get; set; }

    /// <summary>The competition read, for the league source.</summary>
    public string? Competition { get; set; }

    /// <summary>The game's date (yyyy-MM-dd) the numbers were read on, when known.</summary>
    public string? Date { get; set; }

    public int MinMinutes { get; set; }
    public double MinProduction { get; set; }
    public double MaxWageRatio { get; set; }
    public PositionGroup PositionGroup { get; set; }
    public required ReplacementIncumbentResponse Incumbent { get; set; }

    /// <summary>The stats compared, with the incumbent's value in each.</summary>
    public List<ReplacementMetricResponse> Metrics { get; set; } = [];

    /// <summary>How many of the stats compared a candidate needs a value in.</summary>
    public int MetricsNeeded { get; set; }

    /// <summary>The cap of a single stat's ratio.</summary>
    public double MetricRatioCap { get; set; }

    /// <summary>Players read as candidates, before any filter.</summary>
    public int CandidatesRead { get; set; }

    /// <summary>Of them, with enough stats to be compared.</summary>
    public int Comparable { get; set; }

    /// <summary>Of those, with productionRatio at or over minProduction.</summary>
    public int Qualified { get; set; }

    /// <summary>Of those, with a lower cost (or unknown, when asked for): the candidates before the limit cuts them.</summary>
    public int Matching { get; set; }

    /// <summary>Qualified players left out because their cost is unknown (see includeUnknownCost).</summary>
    public int LeftOutUnknownCost { get; set; }

    public List<ReplacementCandidateResponse> Candidates { get; set; } = [];

    public List<string>? Warnings { get; set; }
}

public class ReplacementIncumbentResponse
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }
    public int Minutes { get; set; }

    /// <summary>The wage his club pays: display is the game's text (quote it); amount is raw (pounds sterling per week).</summary>
    public MoneyResponse? Wage { get; set; }

    public string? WageBasis { get; set; }
    public string? ContractEndDate { get; set; }

    /// <summary>Plain mean of his percentiles among the competition's peers (league source only); not itself a percentile.</summary>
    public double? PerformanceScore { get; set; }
}

public class ReplacementMetricResponse
{
    public required string Key { get; set; }
    public bool? LowerIsBetter { get; set; }
    public double? IncumbentValue { get; set; }

    /// <summary>False when the stat isn't compared; reason says why.</summary>
    public bool Used { get; set; }

    public string? Reason { get; set; }
}

public class ReplacementCandidateResponse
{
    public int Rank { get; set; }
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }
    public string? Team { get; set; }
    public int Minutes { get; set; }

    /// <summary>Mean of his per-stat ratios x 100: 100 = produces what the incumbent does.</summary>
    public double ProductionRatio { get; set; }

    public int MetricsCompared { get; set; }

    /// <summary>The lowest of his per-stat ratios (each clamped 0..1.5): a good average hiding a stat near 0 shows here.</summary>
    public double MinMetricRatio { get; set; }
    public List<ReplacementMetricRatioResponse> MetricRatios { get; set; } = [];

    /// <summary>Plain mean of his percentiles among the competition's peers (league source only).</summary>
    public double? PerformanceScore { get; set; }

    /// <summary>"known" (his club's wage from the contract), "estimated" (midpoint of the scouts' wage-demand range) or "unknown".</summary>
    public required string CostConfidence { get; set; }

    public MoneyResponse? Wage { get; set; }

    /// <summary>"club", "fullContract" or "scoutRangeMidpoint"; absent when the cost is unknown.</summary>
    public string? WageBasis { get; set; }

    /// <summary>The scouts' wage-demand range as the game writes it.</summary>
    public string? WageRange { get; set; }

    /// <summary>His wage / the incumbent's: a unit-free ratio, below 1 = cheaper.</summary>
    public double? WageVsIncumbent { get; set; }

    public string? Value { get; set; }
    public string? ContractEndDate { get; set; }
}

public class ReplacementMetricRatioResponse
{
    public required string Key { get; set; }
    public double Value { get; set; }
    public double Ratio { get; set; }
}
