using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Serialization;

namespace FootballManager.Infrastructure.Dtos.History;

/// <summary>A season at a club: where, how he came, and his league line (named under SeasonStatLeagueOnly).</summary>
internal sealed class BridgeSeasonEntryDto
{
    [JsonPropertyName(HistoryConstants.Year)]
    public string? Year { get; set; }

    [JsonPropertyName(HistoryConstants.Club)]
    public string? Club { get; set; }

    [JsonPropertyName(HistoryConstants.Division)]
    public string? Division { get; set; }

    [JsonPropertyName(HistoryConstants.Transfer)]
    public string? Transfer { get; set; }

    [JsonPropertyName(HistoryConstants.Fee), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? Fee { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.Type)]
    public string? LeagueType { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.Appearances), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueAppearances { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.Goals), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueGoals { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.Assists), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueAssists { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.AverageRating), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueAverageRating { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.PassCompletionPercentage), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeaguePassCompletionPercentage { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.TacklesWonPer90), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueTacklesWonPer90 { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.DribblesMadePer90), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueDribblesMadePer90 { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.PlayerOfTheMatchAwards), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeaguePlayerOfTheMatchAwards { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.YellowCards), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueYellowCards { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.RedCards), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueRedCards { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.CleanSheets), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueCleanSheets { get; set; }

    [JsonPropertyName(HistoryConstants.LeaguePrefix + HistoryConstants.Conceded), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueConceded { get; set; }
}
