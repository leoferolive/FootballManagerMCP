using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Teams;

/// <summary>One of the user's club's teams (its first team, reserves, a youth team): its id, name and division.</summary>
internal sealed class BridgeClubTeamDto
{
    [JsonPropertyName(GameConstants.UniqueId)]
    public int? Id { get; set; }

    [JsonPropertyName(GameConstants.Name)]
    public string? Name { get; set; }

    [JsonPropertyName(TeamConstants.DivisionName)]
    public string? League { get; set; }

    [JsonPropertyName(TeamConstants.PlayerCount)]
    public int? PlayerCount { get; set; }
}
