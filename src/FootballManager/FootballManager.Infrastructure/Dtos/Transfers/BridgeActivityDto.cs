using System.Text.Json;
using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Transfers;

/// <summary>The club's transfer activity screen: one reference per person with a proposal either way.</summary>
internal sealed class BridgeActivityDto
{
    [JsonPropertyName(TransferConstants.ActivityPlayers)]
    public List<JsonElement>? People { get; set; }
}

/// <summary>One person of the transfer activity screen: one reference per proposal on him.</summary>
internal sealed class BridgeActivityPersonDto
{
    [JsonPropertyName(TransferConstants.ActivityOffers)]
    public List<JsonElement>? Offers { get; set; }
}
