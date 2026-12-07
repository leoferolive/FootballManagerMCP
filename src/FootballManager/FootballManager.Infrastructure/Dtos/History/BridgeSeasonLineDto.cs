using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Serialization;

namespace FootballManager.Infrastructure.Dtos.History;

/// <summary>One of a season's lines (SeasonStats): a kind of competition and the player's numbers in it.</summary>
internal sealed class BridgeSeasonLineDto
{
    [JsonPropertyName(HistoryConstants.Type)]
    public string? Type { get; set; }

    [JsonPropertyName(HistoryConstants.Appearances), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? Appearances { get; set; }

    [JsonPropertyName(HistoryConstants.Goals), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? Goals { get; set; }

    [JsonPropertyName(HistoryConstants.Assists), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? Assists { get; set; }

    [JsonPropertyName(HistoryConstants.AverageRating), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? AverageRating { get; set; }

    [JsonPropertyName(HistoryConstants.PassCompletionPercentage), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? PassCompletionPercentage { get; set; }

    [JsonPropertyName(HistoryConstants.TacklesWonPer90), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? TacklesWonPer90 { get; set; }

    [JsonPropertyName(HistoryConstants.DribblesMadePer90), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? DribblesMadePer90 { get; set; }

    [JsonPropertyName(HistoryConstants.PlayerOfTheMatchAwards), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? PlayerOfTheMatchAwards { get; set; }

    [JsonPropertyName(HistoryConstants.YellowCards), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? YellowCards { get; set; }

    [JsonPropertyName(HistoryConstants.RedCards), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? RedCards { get; set; }

    [JsonPropertyName(HistoryConstants.CleanSheets), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? CleanSheets { get; set; }

    [JsonPropertyName(HistoryConstants.Conceded), JsonConverter(typeof(LenientNumberJsonConverter))]
    public double? Conceded { get; set; }
}
