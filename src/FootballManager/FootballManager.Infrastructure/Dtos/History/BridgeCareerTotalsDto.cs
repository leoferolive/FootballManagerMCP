using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Serialization;

namespace FootballManager.Infrastructure.Dtos.History;

/// <summary>A player's name, whether the user may see his career, and the career's totals in the league.</summary>
internal sealed class BridgeCareerTotalsDto
{
    [JsonPropertyName(GameConstants.Name)]
    public string? Name { get; set; }

    [JsonPropertyName(HistoryConstants.CanViewCareerStats)]
    public bool? CanViewCareerStats { get; set; }

    [JsonPropertyName(HistoryConstants.TotalLeagueAppearances), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueAppearances { get; set; }

    [JsonPropertyName(HistoryConstants.TotalLeagueGoals), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueGoals { get; set; }

    [JsonPropertyName(HistoryConstants.TotalLeagueAssists), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueAssists { get; set; }

    [JsonPropertyName(HistoryConstants.TotalLeagueAverageRating), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueAverageRating { get; set; }

    [JsonPropertyName(HistoryConstants.TotalLeagueCleanSheets), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeagueCleanSheets { get; set; }

    [JsonPropertyName(HistoryConstants.TotalLeaguePlayerOfTheMatchAwards), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? LeaguePlayerOfTheMatchAwards { get; set; }

    [JsonPropertyName(HistoryConstants.TotalAppearances), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? Appearances { get; set; }

    [JsonPropertyName(HistoryConstants.TotalGoals), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? Goals { get; set; }
}
