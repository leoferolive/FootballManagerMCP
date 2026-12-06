using FootballManager.Domain.Common;
using FootballManager.Domain.Players;

namespace FootballManager.Domain.CostBenefit;

/// <summary>
/// The user's squad's performance (percentiles against position-group peers) set beside what each player costs
/// (wage, contract, age). Everything is a ratio or a plain reading of the game's numbers: the unit of the raw
/// money is unconfirmed (<see cref="MoneyValue.RawUnit"/>), so cost ratios are relative within this one save.
/// </summary>
public class SquadCostBenefit
{
    public const string Method =
        "performanceScore = mean of the player's percentiles (0-100, higher is better) over the metricsUsed stats of his position " +
        "group, as in get_player_percentiles (peers: players who can play the group, with minMinutes, in the competition's clubs). " +
        "wageVsSquadMedian = his raw wage / the median raw wage of the squad's players with a known wage (the unit cancels, so it " +
        "is a ratio relative to this squad only). performancePerWage = performanceScore / wageVsSquadMedian: percentile points " +
        "per squad-median wage, to compare players of this save with each other, not a price. Contract months are whole months " +
        "from the game's date to the end date; expiringSoon is 6 or fewer.";

    public required string Competition { get; set; }

    /// <summary>The game's date (yyyy-MM-dd) the numbers were read on; null when the game didn't say.</summary>
    public string? Date { get; set; }

    public int MinMinutes { get; set; }

    /// <summary>
    /// The median of the raw wages of the squad's players with a known wage: the yardstick of wageVsSquadMedian. Raw
    /// amount only, unit unconfirmed.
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
    public int Minutes { get; set; }

    /// <summary>
    /// Mean of his percentiles (0-100) over the metrics counted in <see cref="MetricsUsed"/>; null when he has none
    /// (too few minutes, not in the competition's clubs).
    /// </summary>
    public double? PerformanceScore { get; set; }

    public int MetricsUsed { get; set; }

    /// <summary>Why he has no performance score, or how far to trust it (a small peer group).</summary>
    public string? PerformanceNote { get; set; }

    /// <summary>His wage as the game gives it: display (the game's text) and the raw amount (unit unconfirmed).</summary>
    public MoneyValue? Wage { get; set; }

    /// <summary>The game's own text for his value, e.g. "40K € - 55K €".</summary>
    public string? Value { get; set; }

    /// <summary>"known" (a wage above zero came from the game) or "unknown" (none, zero, or only part of the contract came).</summary>
    public required string CostConfidence { get; set; }

    /// <summary>His raw wage divided by <see cref="SquadCostBenefit.SquadMedianWage"/>: 1 = the squad's typical wage. A ratio, so the unit cancels.</summary>
    public double? WageVsSquadMedian { get; set; }

    /// <summary>
    /// PerformanceScore divided by WageVsSquadMedian: percentile points per squad-median wage. Higher = more
    /// performance for the wage, relative to this squad only. Null when either is missing.
    /// </summary>
    public double? PerformancePerWage { get; set; }

    /// <summary>yyyy-MM-dd; null when the contract has no end date.</summary>
    public string? ContractEndDate { get; set; }

    /// <summary>Whole months from the game's date to the contract's end (0 when it already ended).</summary>
    public int? ContractMonthsLeft { get; set; }

    /// <summary>True when ContractMonthsLeft is 6 or less.</summary>
    public bool? ExpiringSoon { get; set; }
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
