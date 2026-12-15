using System.Text.Json;
using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Competitions;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Dtos.Transfers;
using FootballManager.Infrastructure.Serialization;

namespace FootballManager.Infrastructure.Dtos.Players;

/// <summary>A player's requested properties, keyed by the game's property paths.</summary>
internal sealed class BridgePlayerDto
{
    [JsonPropertyName(GameConstants.UniqueId)]
    public int? Id { get; set; }

    [JsonPropertyName(GameConstants.Name)]
    public string? Name { get; set; }

    [JsonPropertyName(GameConstants.Age)]
    public int? Age { get; set; }

    [JsonPropertyName(GameConstants.Positions)]
    public string? Positions { get; set; }

    [JsonPropertyName(GameConstants.PositionMask)]
    public ulong? PositionMask { get; set; }

    [JsonPropertyName(GameConstants.PreferredFoot)]
    public int? PreferredFoot { get; set; }

    [JsonPropertyName(GameConstants.PreferredFootLabel)]
    public string? PreferredFootLabel { get; set; }

    [JsonPropertyName(GameConstants.LeftFoot)]
    public int? LeftFoot { get; set; }

    [JsonPropertyName(GameConstants.RightFoot)]
    public int? RightFoot { get; set; }

    [JsonPropertyName(GameConstants.BestRole)]
    public string? BestRole { get; set; }

    [JsonPropertyName(GameConstants.Personality)]
    public string? Personality { get; set; }

    [JsonPropertyName(GameConstants.Morale)]
    public string? Morale { get; set; }

    /// <summary>Percent; the game sends -1 while the player is injured.</summary>
    [JsonPropertyName(GameConstants.Condition)]
    public int? Condition { get; set; }

    [JsonPropertyName(GameConstants.Sharpness)]
    public int? MatchSharpness { get; set; }

    [JsonPropertyName(GameConstants.IsInjured)]
    public bool? IsInjured { get; set; }

    [JsonPropertyName(GameConstants.AverageRating)]
    public double? AverageRating { get; set; }

    [JsonPropertyName(GameConstants.Statuses)]
    [JsonConverter(typeof(CappedListJsonConverter<BridgePlayerStatusDto>))]
    public List<BridgePlayerStatusDto>? Statuses { get; set; }

    [JsonPropertyName(GameConstants.TeamStatuses)]
    [JsonConverter(typeof(CappedListJsonConverter<BridgePlayerStatusDto>))]
    public List<BridgePlayerStatusDto>? TeamStatuses { get; set; }

    [JsonPropertyName(ContractConstants.LoanIsValid)]
    public bool? LoanIsValid { get; set; }

    [JsonPropertyName(GameConstants.BansOverview)]
    public List<BridgeBanOverviewDto>? BansOverview { get; set; }

    [JsonPropertyName(GameConstants.TrialIsValid)]
    public bool? TrialIsValid { get; set; }

    // yyyy-MM-dd, as the plugin writes the game's dates.
    [JsonPropertyName(GameConstants.TrialEndDate)]
    public string? TrialEndDate { get; set; }

    // For the club's players on loan out: the club he is on loan at, and the day the loan ends (yyyy-MM-dd).
    [JsonPropertyName(TeamConstants.LoanClubName)]
    public string? LoanClubName { get; set; }

    [JsonPropertyName(TeamConstants.LoanEndDate)]
    public string? LoanEndDate { get; set; }

    // The contract, only present when asked for (the squad's includeContracts).
    [JsonPropertyName(ContractConstants.EndDate)]
    public string? ContractEndDate { get; set; }

    [JsonPropertyName(ContractConstants.HasEndDate)]
    public bool? ContractHasEndDate { get; set; }

    [JsonPropertyName(ContractConstants.Type)]
    public BridgeSortedValueDto? ContractType { get; set; }

    [JsonPropertyName(ContractConstants.Status)]
    public BridgeSortedValueDto? ContractStatus { get; set; }

    [JsonPropertyName(ContractConstants.Wage)]
    public BridgeOptionDto? ContractWage { get; set; }

    [JsonPropertyName(ContractConstants.FullWage)]
    public BridgeSortedValueDto? ContractFullWage { get; set; }

    [JsonPropertyName(ContractConstants.TransferValue)]
    public BridgeTransferValueDto? ContractValue { get; set; }

    [JsonPropertyName(ContractConstants.TransferStatus)]
    public BridgeTransferStatusDto? ContractTransferStatus { get; set; }

    // The transfer report's reads: the loan status and the offer and interest lists (see TransferConstants).
    [JsonPropertyName(TransferConstants.LoanStatus)]
    public BridgeTransferStatusDto? LoanStatus { get; set; }

    [JsonPropertyName(TransferConstants.OffersList)]
    public List<BridgeOfferEntryDto>? TransferOffers { get; set; }

    [JsonPropertyName(TransferConstants.InterestsList)]
    public List<BridgeOfferEntryDto>? TransferOffersAndInterests { get; set; }

    // What a renewal needs, only present when asked for (the transfer report).
    [JsonPropertyName(ContractConstants.SquadStatus)]
    public BridgeSortedValueDto? ContractSquadStatus { get; set; }

    [JsonPropertyName(ContractConstants.Bonuses)]
    public BridgeAddOnListDto? ContractBonuses { get; set; }

    [JsonPropertyName(ContractConstants.Clauses)]
    public BridgeAddOnListDto? ContractClauses { get; set; }

    [JsonPropertyName(ContractConstants.StartDate)]
    public string? ContractStartDate { get; set; }

    [JsonPropertyName(ContractConstants.FutureSquadStatus)]
    public BridgeSortedValueDto? FutureSquadStatus { get; set; }

    [JsonPropertyName(ContractConstants.ActualPlayingTime)]
    public BridgeSortedValueDto? ActualPlayingTime { get; set; }

    [JsonPropertyName(ContractConstants.ComparedWithAgreed)]
    public string? ComparedWithAgreed { get; set; }

    // A loan contract's own values, read for the players on loan out with includeContracts.
    [JsonPropertyName(ContractConstants.LoanStartDate)]
    public string? LoanStartDate { get; set; }

    [JsonPropertyName(ContractConstants.LoanWage)]
    public BridgeSortedValueDto? LoanWage { get; set; }

    [JsonPropertyName(ContractConstants.LoanWageContribution)]
    public string? LoanWageContribution { get; set; }

    [JsonPropertyName(ContractConstants.LoanMonthlyFee)]
    public BridgeSortedValueDto? LoanMonthlyFee { get; set; }

    [JsonPropertyName(ContractConstants.LoanUnusedMonthlyFee)]
    public BridgeSortedValueDto? LoanUnusedMonthlyFee { get; set; }

    [JsonPropertyName(ContractConstants.LoanTerms)]
    public List<BridgeAddOnDto>? LoanTerms { get; set; }

    [JsonPropertyName(ContractConstants.LoanOptions)]
    public List<BridgeAddOnDto>? LoanOptions { get; set; }

    [JsonPropertyName(ContractConstants.RenewalAdvice)]
    public string? RenewalAdvice { get; set; }

    [JsonPropertyName(ContractConstants.CanBeOffered)]
    public bool? CanBeOfferedContract { get; set; }

    [JsonPropertyName(ContractConstants.ActiveOffersCount)]
    public int? ActiveTransferOffersCount { get; set; }

    [JsonPropertyName(GameConstants.CurrentAbility)]
    public int? CurrentAbility { get; set; }

    [JsonPropertyName(GameConstants.PotentialAbility)]
    public int? PotentialAbility { get; set; }

    // This season's numbers, only present when asked for.
    [JsonPropertyName(GameConstants.Appearances), JsonConverter(typeof(StatValueJsonConverter))]
    public double? Appearances { get; set; }

    [JsonPropertyName(GameConstants.Minutes), JsonConverter(typeof(StatValueJsonConverter))]
    public double? Minutes { get; set; }

    [JsonPropertyName(GameConstants.Goals), JsonConverter(typeof(StatValueJsonConverter))]
    public double? Goals { get; set; }

    [JsonPropertyName(GameConstants.Assists), JsonConverter(typeof(StatValueJsonConverter))]
    public double? Assists { get; set; }

    [JsonPropertyName(GameConstants.ExpectedGoals), JsonConverter(typeof(StatValueJsonConverter))]
    public double? ExpectedGoals { get; set; }

    [JsonPropertyName(GameConstants.NonPenaltyExpectedGoals), JsonConverter(typeof(StatValueJsonConverter))]
    public double? NonPenaltyExpectedGoals { get; set; }

    [JsonPropertyName(GameConstants.ExpectedGoalsOverperformance), JsonConverter(typeof(StatValueJsonConverter))]
    public double? ExpectedGoalsOverperformance { get; set; }

    [JsonPropertyName(GameConstants.ExpectedGoalsPerShot), JsonConverter(typeof(StatValueJsonConverter))]
    public double? ExpectedGoalsPerShot { get; set; }

    [JsonPropertyName(GameConstants.ExpectedAssists), JsonConverter(typeof(StatValueJsonConverter))]
    public double? ExpectedAssists { get; set; }

    [JsonPropertyName(GameConstants.ShotsPer90), JsonConverter(typeof(StatValueJsonConverter))]
    public double? ShotsPer90 { get; set; }

    [JsonPropertyName(GameConstants.ShotsOnTarget), JsonConverter(typeof(StatValueJsonConverter))]
    public double? ShotsOnTarget { get; set; }

    [JsonPropertyName(GameConstants.KeyPasses), JsonConverter(typeof(StatValueJsonConverter))]
    public double? KeyPasses { get; set; }

    [JsonPropertyName(GameConstants.ChancesCreated), JsonConverter(typeof(StatValueJsonConverter))]
    public double? ChancesCreated { get; set; }

    [JsonPropertyName(GameConstants.PassCompletionPercentage), JsonConverter(typeof(StatValueJsonConverter))]
    public double? PassCompletionPercentage { get; set; }

    /// <summary>
    /// Every other requested path: the attribute range bounds, keyed like "AttributeFinishing.AttributeMinValue"
    /// (the game sends 0 for a bound it masks, attributes being 1-20), and the stat groups' numbers, keyed by
    /// their property ("PressuresAttemptedPer90").
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement> ExtraPaths { get; set; } = [];
}
