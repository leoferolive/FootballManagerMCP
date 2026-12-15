using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Players;

/// <summary>The competition of the user's next fixture, by its id.</summary>
internal sealed class BridgeNextFixtureCompetitionDto
{
    [JsonPropertyName(GameConstants.NextFixtureCompetitionId)]
    public int? CompetitionId { get; set; }
}
