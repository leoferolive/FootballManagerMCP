using FootballManager.Api.Responses.Common;
using FootballManager.Domain.Players;

namespace FootballManager.Api.Responses.CostBenefit;

public class SquadCostBenefitResponse
{
    /// <summary>The competition whose clubs' players are the peers.</summary>
    public required string Competition { get; set; }

    /// <summary>The game's date (yyyy-MM-dd) the numbers were read on.</summary>
    public string? Date { get; set; }

    public int MinMinutes { get; set; }

    /// <summary>The raw unit of every amount here is pounds sterling (wages per week), verified live; not the user's currency; cost ratios are relative within this save.</summary>
    public required string RawUnit { get; set; }

    /// <summary>How performanceScore, wageVsSquadMedian and performancePerWage are worked out.</summary>
    public required string Method { get; set; }

    /// <summary>The age bands of ageStage.</summary>
    public required string AgeStages { get; set; }

    /// <summary>The median raw wage of the squad's players with a known wage (amount only).</summary>
    public MoneyResponse? SquadMedianWage { get; set; }

    public List<PlayerCostBenefitResponse> Players { get; set; } = [];

    public List<string>? Warnings { get; set; }
}

public class PlayerCostBenefitResponse
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }
    public string? AgeStage { get; set; }
    public PositionGroup? PositionGroup { get; set; }
    public int? Minutes { get; set; }

    /// <summary>Plain mean of his percentiles over metricsUsed stats (not itself a percentile; bunched toward 50); absent when he has none.</summary>
    public double? PerformanceScore { get; set; }

    public int MetricsUsed { get; set; }
    public string? PerformanceNote { get; set; }

    /// <summary>His cost: display is the game's text (quote it); amount is the raw number (pounds sterling per week). See wageBasis.</summary>
    public MoneyResponse? Wage { get; set; }

    /// <summary>"club" (what the user's club pays) or "fullContract" (the game gave no club wage, so the whole contract's wage stands in); absent when no wage is known.</summary>
    public string? WageBasis { get; set; }

    /// <summary>The game's own text for his value.</summary>
    public string? Value { get; set; }

    /// <summary>"known" or "unknown": whether the game gave a wage above zero.</summary>
    public required string CostConfidence { get; set; }

    /// <summary>Raw wage / the squad's median raw wage (1 = typical); a unit-free ratio.</summary>
    public double? WageVsSquadMedian { get; set; }

    /// <summary>His wage's rank (0-100) among the squad's players with a known wage; absent under 5 of them.</summary>
    public double? WagePercentileInSquad { get; set; }

    /// <summary>His performanceScore's rank (0-100) among the scored players of his positionGroup (5 or more), else of the whole squad's; absent under 5.</summary>
    public double? PerformancePercentileInSquad { get; set; }

    /// <summary>Which players performancePercentileInSquad ranks him among.</summary>
    public string? PerformanceRankBasis { get; set; }

    /// <summary>performancePercentileInSquad - wagePercentileInSquad: positive = ranks higher on the pitch than on the wage scale. Indicative.</summary>
    public double? ValueGap { get; set; }

    public string? ContractEndDate { get; set; }
    public int? ContractMonthsLeft { get; set; }

    /// <summary>Present (true) when the contract has 6 months or fewer left; false otherwise when the end is known.</summary>
    public bool? ExpiringSoon { get; set; }
}
