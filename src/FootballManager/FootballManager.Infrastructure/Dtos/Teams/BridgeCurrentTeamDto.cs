using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Teams;

/// <summary>The game's current team and the user's club's main team, to tell whether the user's is the current one.</summary>
internal sealed class BridgeCurrentTeamDto
{
    [JsonPropertyName(GameConstants.TeamId)]
    public int? Current { get; set; }

    [JsonPropertyName(TeamConstants.OwnTeamIdPath)]
    public int? Own { get; set; }
}
