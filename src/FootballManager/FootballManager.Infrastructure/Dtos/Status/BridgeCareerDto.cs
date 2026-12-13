using System.Text.Json;
using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Status;

internal sealed class BridgeCareerDto
{
    [JsonPropertyName(StatusConstants.TeamName)]
    public string? Team { get; set; }

    /// <summary>The game's current team and the user's club's main team: they differ while another team's read is applied.</summary>
    [JsonPropertyName(StatusConstants.TeamId)]
    public int? TeamId { get; set; }

    [JsonPropertyName(StatusConstants.OwnTeamId)]
    public int? OwnTeamId { get; set; }

    /// <summary>The next fixture's record, or null/a null-reference record when the team has none.</summary>
    [JsonPropertyName(StatusConstants.NextFixture)]
    public JsonElement? NextFixture { get; set; }

    [JsonPropertyName(StatusConstants.NextFixtureDate)]
    public string? NextFixtureDate { get; set; }

    [JsonPropertyName(StatusConstants.LiveMatch)]
    public bool? LiveMatch { get; set; }
}
