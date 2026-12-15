using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Competitions;
using FootballManager.Infrastructure.Serialization;

namespace FootballManager.Infrastructure.Dtos.Players;

/// <summary>
/// A single player's bio and public situation, keyed by the game's property paths, with the contract summary the game
/// shows for any player (the contract paths are the base class's) and, when asked for, his season's numbers.
/// </summary>
internal sealed class BridgePlayerBioDto : BridgePlayerContractDto
{
    [JsonPropertyName(GameConstants.UniqueId)]
    public int? Id { get; set; }

    [JsonPropertyName(GameConstants.Name)]
    public string? Name { get; set; }

    [JsonPropertyName(GameConstants.Age)]
    public int? Age { get; set; }

    /// <summary>Every position he can play, as a mask of position bits (no side bits).</summary>
    [JsonPropertyName(GameConstants.PositionMask)]
    public ulong? PositionMask { get; set; }

    [JsonPropertyName(GameConstants.Personality)]
    public string? Personality { get; set; }

    [JsonPropertyName(GameConstants.IsInjured)]
    public bool? IsInjured { get; set; }

    [JsonPropertyName(GameConstants.AverageRating)]
    public double? AverageRating { get; set; }

    [JsonPropertyName(GameConstants.TrialIsValid)]
    public bool? TrialIsValid { get; set; }

    [JsonPropertyName(GameConstants.TrialEndDate)]
    public string? TrialEndDate { get; set; }

    [JsonPropertyName(PlayerProfileConstants.DateOfBirth)]
    public string? DateOfBirth { get; set; }

    [JsonPropertyName(PlayerProfileConstants.Height)]
    public int? Height { get; set; }

    [JsonPropertyName(PlayerProfileConstants.Nationalities)]
    public string? Nationalities { get; set; }

    [JsonPropertyName(PlayerProfileConstants.HomeGrown)]
    public string? HomeGrown { get; set; }

    [JsonPropertyName(PlayerProfileConstants.MediaDescription)]
    public string? MediaDescription { get; set; }

    [JsonPropertyName(PlayerProfileConstants.MediaHandling)]
    public string? MediaHandling { get; set; }

    [JsonPropertyName(PlayerProfileConstants.Traits)]
    public List<BridgePlayerTraitDto>? Traits { get; set; }

    [JsonPropertyName(PlayerProfileConstants.ClubId)]
    public int? ClubId { get; set; }

    [JsonPropertyName(ScoutingConstants.ClubName)]
    public string? Club { get; set; }

    [JsonPropertyName(PlayerProfileConstants.NaturalPosition)]
    public string? NaturalPosition { get; set; }

    [JsonPropertyName(PlayerProfileConstants.InternationalCaps)]
    public int? InternationalCaps { get; set; }

    [JsonPropertyName(PlayerProfileConstants.InternationalGoals)]
    public int? InternationalGoals { get; set; }

    [JsonPropertyName(PlayerProfileConstants.CareerAppearances)]
    public int? CareerAppearances { get; set; }

    [JsonPropertyName(PlayerProfileConstants.CareerGoals)]
    public int? CareerGoals { get; set; }

    [JsonPropertyName(PlayerProfileConstants.CareerLeagueAppearances)]
    public int? CareerLeagueAppearances { get; set; }

    [JsonPropertyName(PlayerProfileConstants.CareerLeagueGoals)]
    public int? CareerLeagueGoals { get; set; }

    [JsonPropertyName(PlayerProfileConstants.LoanStatus)]
    public BridgeTransferStatusDto? LoanStatus { get; set; }

    [JsonPropertyName(PlayerProfileConstants.LoanIsValid)]
    public bool? LoanIsValid { get; set; }

    [JsonPropertyName(TeamConstants.LoanEndDate)]
    public string? LoanEndDate { get; set; }

    [JsonPropertyName(PlayerProfileConstants.ContractClub)]
    public string? ContractClub { get; set; }

    [JsonPropertyName(PlayerProfileConstants.InterestedClubsCount)]
    public int? InterestedClubsCount { get; set; }

    [JsonPropertyName(ContractConstants.ActiveOffersCount)]
    public int? ActiveTransferOffersCount { get; set; }

    [JsonPropertyName(PlayerProfileConstants.CurrentInjury)]
    public BridgeInjuryDto? CurrentInjury { get; set; }

    [JsonPropertyName(PlayerProfileConstants.InjuryIsRecurring)]
    public bool? CurrentInjuryIsRecurring { get; set; }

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
}
