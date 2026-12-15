using FootballManager.Domain.Common;
using FootballManager.Domain.Players;

namespace FootballManager.Domain.Replacements;

/// <summary>Where the candidates of a replacement audit come from.</summary>
public enum ReplacementSource
{
    /// <summary>The players of one competition's clubs (the user's league unless another is asked for), with the minutes asked.</summary>
    League,

    /// <summary>The scouting centre's recommendations.</summary>
    Recommendations,

    /// <summary>The user's shortlist.</summary>
    Shortlist,

    /// <summary>The game's player search as its screen holds it.</summary>
    Search,

    /// <summary>Another squad of the user's club (a youth team, the reserves), chosen with the squad parameter.</summary>
    Squad
}

/// <summary>
/// One of the user's players (the incumbent) set against players who produce about as much on his position group's stats
/// and cost less. Every figure is a ratio or a rank of the game's numbers: the unit of the raw money is pounds sterling
/// (<see cref="MoneyValue.RawUnit"/>) and not the user's currency, so costs are compared as ratios and quoted by their display.
/// </summary>
public class ReplacementAudit
{
    /// <summary>The cap a single stat's ratio is held to, so one extreme stat can't make up for the others.</summary>
    public const double MaxMetricRatio = 1.5;

    public const string Method =
        "For each stat of the position group (positionGroup's default set, or the metrics asked for) where the incumbent's per-90 " +
        "value is above 0, the candidate's ratio is his value / the incumbent's (a stat where less is better: the incumbent's / his), " +
        "never below 0 and capped at 1.5 so one extreme stat can't pay for the rest (a stat where less is better and the incumbent has 0 isn't compared). productionRatio is the plain mean of those " +
        "ratios x 100 (100 = produces what the incumbent does; 90 = 90% of it), over the metricsCompared stats; stats on which every " +
        "peer has the same value (an untracked league) or the candidate has none are left out, and a candidate needs at least half of " +
        "the stats (and 3, when there are 3 or more). The stats overlap (a striker's shots, shots on target and npxG count several " +
        "times) and one season's per-90 rates are noisy, so read it as a rough screen, not a verdict. Candidates qualify at " +
        "productionRatio >= minProduction (default 90). Cost: wageVsIncumbent = the candidate's raw wage / the incumbent's: a " +
        "unit-free ratio, below 1 = cheaper, never money (quote wage.display). Per-90 numbers of different leagues aren't level-adjusted " +
        "(a foreign league, or a scouting list, mixes leagues of other levels and styles): read productionRatio as rough there. costConfidence 'known' = the wage his club pays now " +
        "from the game's contract (wageBasis 'club', or 'fullContract' when the game gave none for the club); 'estimated' = the " +
        "midpoint of the scouts' wage-demand range (wageBasis 'scoutRangeMidpoint': what he would ask, not what he is paid, and " +
        "wide while he is little scouted; the wage he is paid now is usually lower, so known candidates look cheaper than estimated ones " +
        "in wageVsIncumbent, maxWageRatio and rankBy 'cost'; a range the scouts don't know is unknown, not a wage); 'unknown' = neither (no ratio; listed only with includeUnknownCost). Only candidates " +
        "with wageVsIncumbent below maxWageRatio (default 1) are listed. Ranked by productionRatio (rankBy 'production') or by the " +
        "lowest wageVsIncumbent (rankBy 'cost'), unknown costs last. League candidates also carry performanceScore (the plain mean " +
        "of their percentiles among the competition's peers of the group, as get_squad_cost_benefit's). Units, verified live in a R$ save: the " +
        "contract wage and the scouts' wage range both carry raw numbers about 27 times smaller than their R$ per-month display, the " +
        "same factor as the squad's wages (GBP per week); the contract wage equalled the whole contract's wage on all 12 other-club rows read from " +
        "the scouting lists. NOT verified: the same contract paths on the squad rows of a league's clubs (the 'league' source) read live, " +
        "and a wage shown for a player on loan (it may be a share). Nothing is read from hidden data. No buy advice: fit, fee, availability and the player's " +
        "own willingness aren't judged.";

    public const string CostConfidenceKnown = "known";
    public const string CostConfidenceEstimated = "estimated";
    public const string CostConfidenceUnknown = "unknown";

    /// <summary>The wageBasis of an estimated cost.</summary>
    public const string ScoutRangeMidpoint = "scoutRangeMidpoint";

    public ReplacementSource Source { get; set; }

    /// <summary>The competition read for a league source, else null.</summary>
    public string? Competition { get; set; }

    /// <summary>The game's date (yyyy-MM-dd) the numbers were read on, when known.</summary>
    public string? Date { get; set; }

    public int MinMinutes { get; set; }
    public double MinProduction { get; set; }
    public double MaxWageRatio { get; set; }
    public PositionGroup PositionGroup { get; set; }
    public required ReplacementIncumbent Incumbent { get; set; }

    /// <summary>The stats compared, with the incumbent's value in each.</summary>
    public List<ReplacementMetric> Metrics { get; set; } = [];

    /// <summary>How many of the stats compared a candidate needs a value in (half of them, and 3 when there are 3 or more).</summary>
    public int MetricsNeeded { get; set; }

    /// <summary>The cap of a single stat's ratio, 1.5.</summary>
    public double MetricRatioCap { get; set; } = MaxMetricRatio;

    /// <summary>Players read as candidates (before any filter).</summary>
    public int CandidatesRead { get; set; }

    /// <summary>Of them, those with enough stats to be compared.</summary>
    public int Comparable { get; set; }

    /// <summary>Of those, with productionRatio at or over minProduction.</summary>
    public int Qualified { get; set; }

    /// <summary>Of those, with the cost lower (or unknown, when asked for): the candidates before the limit cuts them.</summary>
    public int Matching { get; set; }

    /// <summary>Qualified players left out because their cost is unknown (see includeUnknownCost).</summary>
    public int LeftOutUnknownCost { get; set; }

    public List<ReplacementCandidate> Candidates { get; set; } = [];

    public List<string> Warnings { get; set; } = [];
}

public class ReplacementIncumbent
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }
    public int Minutes { get; set; }

    /// <summary>The wage his club pays (raw pounds sterling per week, and the game's text); see <see cref="WageBasis"/>.</summary>
    public MoneyValue? Wage { get; set; }

    public string? WageBasis { get; set; }
    public string? ContractEndDate { get; set; }

    /// <summary>Plain mean of his percentiles among the competition's peers (league source only).</summary>
    public double? PerformanceScore { get; set; }
}

public class ReplacementMetric
{
    public required string Key { get; set; }
    public bool LowerIsBetter { get; set; }

    /// <summary>The incumbent's value in the stat; null when the game has none for him.</summary>
    public double? IncumbentValue { get; set; }

    /// <summary>False when the stat isn't compared (see <see cref="Reason"/>).</summary>
    public bool Used { get; set; }

    public string? Reason { get; set; }
}

public class ReplacementCandidate
{
    public int Rank { get; set; }
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }
    public string? Team { get; set; }
    public int Minutes { get; set; }

    /// <summary>Mean of his per-stat ratios x 100 (100 = produces what the incumbent does). See <see cref="ReplacementAudit.Method"/>.</summary>
    public double ProductionRatio { get; set; }

    public int MetricsCompared { get; set; }

    /// <summary>The lowest of his per-stat ratios (each clamped 0..1.5): a good average hiding a stat near 0 shows here.</summary>
    public double MinMetricRatio { get; set; }
    public List<ReplacementMetricRatio> MetricRatios { get; set; } = [];

    /// <summary>Plain mean of his percentiles among the competition's peers (league source only); not itself a percentile.</summary>
    public double? PerformanceScore { get; set; }

    /// <summary>"known", "estimated" or "unknown".</summary>
    public required string CostConfidence { get; set; }

    /// <summary>His cost: the wage his club pays (known) or the midpoint of the scouts' range (estimated); raw pounds sterling per week and the game's text.</summary>
    public MoneyValue? Wage { get; set; }

    /// <summary>"club", "fullContract" or "scoutRangeMidpoint"; null when the cost is unknown.</summary>
    public string? WageBasis { get; set; }

    /// <summary>The scouts' wage-demand range as the game writes it, when there is one.</summary>
    public string? WageRange { get; set; }

    /// <summary>His wage / the incumbent's, a unit-free ratio (below 1 = cheaper); null when his cost or the incumbent's is unknown.</summary>
    public double? WageVsIncumbent { get; set; }

    /// <summary>The game's text for his value, when it gave one.</summary>
    public string? Value { get; set; }

    public string? ContractEndDate { get; set; }
}

public class ReplacementMetricRatio
{
    public required string Key { get; set; }
    public double Value { get; set; }

    /// <summary>His value against the incumbent's as a ratio (capped at 1.5; 1 = the same).</summary>
    public double Ratio { get; set; }
}
