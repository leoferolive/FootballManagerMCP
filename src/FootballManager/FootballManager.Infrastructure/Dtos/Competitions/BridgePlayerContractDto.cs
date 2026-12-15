using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Scouting;

namespace FootballManager.Infrastructure.Dtos.Competitions;

/// <summary>
/// A player's contract with his club and what he'd cost, keyed by the game's property paths. Not sealed: a squad's
/// player is read with his contract in one go (<see cref="BridgeContractedPlayerDto"/>).
/// </summary>
internal class BridgePlayerContractDto
{
    /// <summary>yyyy-MM-dd; the game dates a contract without an end 1900.</summary>
    [JsonPropertyName(ContractConstants.EndDate)]
    public string? EndDate { get; set; }

    [JsonPropertyName(ContractConstants.HasEndDate)]
    public bool? HasEndDate { get; set; }

    [JsonPropertyName(ContractConstants.Type)]
    public BridgeSortedValueDto? Type { get; set; }

    [JsonPropertyName(ContractConstants.Status)]
    public BridgeSortedValueDto? Status { get; set; }

    /// <summary>What the user's club pays, as a number and as written ("N/A" or "N/D" with 0 when it doesn't apply).</summary>
    [JsonPropertyName(ContractConstants.Wage)]
    public BridgeOptionDto? Wage { get; set; }

    /// <summary>The whole contract's wage (not only the club's share): its number is SortValue.</summary>
    [JsonPropertyName(ContractConstants.FullWage)]
    public BridgeSortedValueDto? FullWage { get; set; }

    [JsonPropertyName(ContractConstants.TransferValue)]
    public BridgeTransferValueDto? Value { get; set; }

    [JsonPropertyName(ContractConstants.TransferStatus)]
    public BridgeTransferStatusDto? TransferStatus { get; set; }
}
