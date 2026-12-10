using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Tactics;

/// <summary>The team's captains.</summary>
internal sealed class BridgeCaptainsDto
{
    [JsonPropertyName(TacticConstants.CaptainId)]
    public int? CaptainId { get; set; }

    [JsonPropertyName(TacticConstants.CaptainName)]
    public string? CaptainName { get; set; }

    [JsonPropertyName(TacticConstants.ViceCaptainId)]
    public int? ViceCaptainId { get; set; }

    [JsonPropertyName(TacticConstants.ViceCaptainName)]
    public string? ViceCaptainName { get; set; }
}

/// <summary>Who is responsible for the set pieces, on the active tactic.</summary>
internal sealed class BridgeSetPieceResponsibilityDto
{
    [JsonPropertyName(TacticConstants.ManagerResponsibleForSetPieces)]
    public bool? ManagerResponsible { get; set; }

    [JsonPropertyName(TacticConstants.ManagerControlsSetPieceTakers)]
    public bool? ManagerControlsTakers { get; set; }

    [JsonPropertyName(TacticConstants.SetPieceTakersResponsibleName)]
    public string? ResponsiblePerson { get; set; }
}
