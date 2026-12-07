using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Competitions;

namespace FootballManager.Infrastructure.Dtos.Scouting;

/// <summary>A player's transfer and loan status, as the game holds them.</summary>
internal sealed class BridgeTransferStatusesDto
{
    [JsonPropertyName(ContractConstants.TransferStatus)]
    public BridgeTransferStatusDto? Transfer { get; set; }

    [JsonPropertyName(TransferConstants.LoanStatus)]
    public BridgeTransferStatusDto? Loan { get; set; }
}
