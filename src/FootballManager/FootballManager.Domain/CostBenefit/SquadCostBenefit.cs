using FootballManager.Domain.Common;
using FootballManager.Domain.Players;

namespace FootballManager.Domain.CostBenefit;

/// <summary>
/// The user's squad's performance (percentiles against position-group peers) set beside what each player costs
/// (wage, contract, age). Everything is a ratio or a plain reading of the game's numbers: the unit of the raw
/// money is pounds sterling (<see cref="MoneyValue.RawUnit"/>) and not the user's currency, so cost ratios are relative within this one save.
/// </summary>
public class SquadCostBenefit
{
    public const string Method =
        "performanceScore = the plain mean of the player's percentiles (0-100, higher is better) over the metricsUsed stats of his " +
        "position group, as in get_player_percentiles (peers: players who can play the group, with minMinutes, in the competition's " +
        "clubs). It is NOT itself a percentile: a mean of many percentiles bunches toward 50, so 60 is already good. Every stat " +
        "weighs the same and some overlap (a striker's shots, shots on target, goals and npxG count several times), so read it as " +
        "a rough summary and compare players of the same positionGroup only (a goalkeeper has only 3 stats). Stats on which every " +
        "peer has the same value (a league the game doesn't track in detail) are left out of the mean. wagePercentileInSquad = his " +
        "raw wage's rank (0-100, ties half) among the squad's players with a known wage; none under 5 known wages. " +
        "performancePercentileInSquad = his performanceScore's rank (0-100, ties half) among the scored players, within his own " +
        "positionGroup when it has 5 or more, else among the whole squad's scored players (performanceRankBasis says which; none under 5), also when only some players are asked for. " +
        "valueGap = performancePercentileInSquad - wagePercentileInSquad: both are ranks, so positive = he ranks higher on the " +
        "pitch than on the wage scale; indicative only. wageVsSquadMedian = raw wage / the squad's median " +
        "raw wage (1 = typical). Wages are ranks and ratios, so the unit of the raw money cancels and they hold only " +
        "within this squad in this save. The cost is the wage the club pays (a loaned-in player's may be only this club's share); " +
        "where the game gives none (N/D) and the whole contract's wage is known, that is used instead and the player has " +
        "wageBasis fullContract (it counts in the ranks and median all the same, so read those players with care). Goalkeepers peak later than the " +
        "ageStage table says. Contract months are whole months from the game's date to the end date; expiringSoon is 6 or fewer.";

    public required string Competition { get; set; }

    /// <summary>The game's date (yyyy-MM-dd) the numbers were read on; null when the game didn't say.</summary>
    public string? Date { get; set; }

    public int MinMinutes { get; set; }

    /// <summary>
    /// The median of the raw wages of the squad's players with a known wage: the yardstick of wageVsSquadMedian. Raw
    /// amount only (pounds sterling, per week).
    /// </summary>
    public MoneyValue? SquadMedianWage { get; set; }

    public List<PlayerCostBenefit> Players { get; set; } = [];

    public List<string> Warnings { get; set; } = [];
}

public class PlayerCostBenefit
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }

    /// <summary>See <see cref="AgeStages"/>; null without an age.</summary>
    public string? AgeStage { get; set; }

    public PositionGroup? PositionGroup { get; set; }
    public int? Minutes { get; set; }

    /// <summary>
    /// Plain mean of his percentiles over the metrics counted in <see cref="MetricsUsed"/> (equal weights, overlapping stats,
    /// bunched toward 50; not a percentile); null when he has none (too few minutes, not in the competition's clubs).
    /// </summary>
    public double? PerformanceScore { get; set; }

    public int MetricsUsed { get; set; }

    /// <summary>Why he has no performance score, or how far to trust it (a small peer group).</summary>
    public string? PerformanceNote { get; set; }

    /// <summary>His cost: display (the game's text) and the raw amount (pounds sterling per week); see <see cref="WageBasis"/>.</summary>
    public MoneyValue? Wage { get; set; }

    /// <summary>
    /// What <see cref="Wage"/> is: "club" (what the user's club pays) or "fullContract" (the game gave none for the club, so the
    /// whole contract's wage stands in); null when no wage is known.
    /// </summary>
    public string? WageBasis { get; set; }

    /// <summary>The game's own text for his value, e.g. "40K € - 55K €".</summary>
    public string? Value { get; set; }

    /// <summary>"known" (a wage above zero came from the game) or "unknown" (none, zero, or only part of the contract came).</summary>
    public required string CostConfidence { get; set; }

    /// <summary>His raw wage divided by <see cref="SquadCostBenefit.SquadMedianWage"/>: 1 = the squad's typical wage. A ratio, so the unit cancels.</summary>
    public double? WageVsSquadMedian { get; set; }

    /// <summary>His wage's rank (0-100, ties half) among the squad's players with a known wage; null under 5 of them.</summary>
    public double? WagePercentileInSquad { get; set; }

    /// <summary>
    /// His PerformanceScore's rank (0-100, ties half) among the scored players: of his own position group when it has 5 or
    /// more, else of the whole squad's scored players (<see cref="PerformanceRankBasis"/>); null under 5 scored players.
    /// </summary>
    public double? PerformancePercentileInSquad { get; set; }

    /// <summary>Which players PerformancePercentileInSquad ranks him among.</summary>
    public string? PerformanceRankBasis { get; set; }

    /// <summary>
    /// PerformancePercentileInSquad - WagePercentileInSquad (-100 to 100): both are ranks, so positive = he ranks higher on
    /// the pitch than on the wage scale. Indicative only. Needs both ranks.
    /// </summary>
    public double? ValueGap { get; set; }

    /// <summary>yyyy-MM-dd; null when the contract has no end date.</summary>
    public string? ContractEndDate { get; set; }

    /// <summary>Whole months from the game's date to the contract's end (0 when it already ended).</summary>
    public int? ContractMonthsLeft { get; set; }

    /// <summary>True when ContractMonthsLeft is 6 or less.</summary>
    public bool? ExpiringSoon { get; set; }
}

/// <summary>The values of <see cref="PlayerCostBenefit.WageBasis"/>.</summary>
public static class WageBases
{
    public const string Club = "club";
    public const string FullContract = "fullContract";
}

/// <summary>The age bands of <see cref="PlayerCostBenefit.AgeStage"/>: one generic table, not per position.</summary>
public static class AgeStages
{
    public const string Young = "young";
    public const string Developing = "developing";
    public const string Peak = "peak";
    public const string Veteran = "veteran";
    public const string Late = "late";

    public const string Description =
        "young: 21 or under; developing: 22-23; peak: 24-29; veteran: 30-32; late: 33 or over (the same for every position).";

    public static string Of(int age)
    {
        return age switch
        {
            <= 21 => Young,
            <= 23 => Developing,
            <= 29 => Peak,
            <= 32 => Veteran,
            _ => Late
        };
    }
}
