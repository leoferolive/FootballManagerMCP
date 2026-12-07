using System.Text.Json;
using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Matches;

/// <summary>The game: whether a match is being played.</summary>
internal sealed class BridgeDuringMatchDto
{
    [JsonPropertyName(LiveMatchConstants.IsDuringMatch)]
    public bool? IsDuringMatch { get; set; }
}

/// <summary>The match in progress (the plugin's "Match" root).</summary>
internal sealed class BridgeLiveMatchDto
{
    [JsonPropertyName(LiveMatchConstants.HomeScore)]
    public int? HomeScore { get; set; }

    [JsonPropertyName(LiveMatchConstants.AwayScore)]
    public int? AwayScore { get; set; }

    [JsonPropertyName(LiveMatchConstants.Clock)]
    public string? Clock { get; set; }

    [JsonPropertyName(LiveMatchConstants.ClockWithoutAddedTime)]
    public string? ClockWithoutAddedTime { get; set; }

    [JsonPropertyName(LiveMatchConstants.Period)]
    public string? Period { get; set; }

    /// <summary>-1 when no added time has been announced.</summary>
    [JsonPropertyName(LiveMatchConstants.AddedTime)]
    public int? AddedTime { get; set; }

    [JsonPropertyName(LiveMatchConstants.HomeTeamName)]
    public string? HomeTeamName { get; set; }

    [JsonPropertyName(LiveMatchConstants.AwayTeamName)]
    public string? AwayTeamName { get; set; }

    [JsonPropertyName(LiveMatchConstants.Opponent)]
    public string? Opponent { get; set; }

    [JsonPropertyName(LiveMatchConstants.IsHomeTeamHuman)]
    public bool? IsHomeTeamHuman { get; set; }

    [JsonPropertyName(LiveMatchConstants.InvolvesHumanTeam)]
    public bool? InvolvesHumanTeam { get; set; }

    [JsonPropertyName(LiveMatchConstants.Competition)]
    public string? Competition { get; set; }

    [JsonPropertyName(LiveMatchConstants.Stadium)]
    public string? Stadium { get; set; }

    [JsonPropertyName(LiveMatchConstants.Attendance)]
    public int? Attendance { get; set; }

    [JsonPropertyName(LiveMatchConstants.Kickoff)]
    public string? Kickoff { get; set; }

    [JsonPropertyName(LiveMatchConstants.HomeLeaguePosition)]
    public string? HomeLeaguePosition { get; set; }

    [JsonPropertyName(LiveMatchConstants.AwayLeaguePosition)]
    public string? AwayLeaguePosition { get; set; }

    [JsonPropertyName(LiveMatchConstants.Weather)]
    public BridgeWeatherDto? Weather { get; set; }

    /// <summary>The substitution rules: seen as one text; a list of texts is joined.</summary>
    [JsonPropertyName(LiveMatchConstants.Rules)]
    public JsonElement? Rules { get; set; }
}

internal sealed class BridgeWeatherDto
{
    public string? WeatherDescriptionString { get; set; }
    public string? WeatherWindDescriptionString { get; set; }
}
