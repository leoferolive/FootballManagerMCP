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

/// <summary>A taker as the game lists them: its place in the list and the person (a reference).</summary>
internal sealed class BridgeSetPieceTakerDto
{
    public int Index { get; set; }
    public BridgeReferenceDto? Player { get; set; }
}

/// <summary>The three responsibilities of set pieces: each a person and whether the user's manager controls it.</summary>
internal sealed class BridgeSetPieceResponsibilitiesDto
{
    [JsonPropertyName("SetPieceTakersResponsibilityPerson")]
    public BridgeReferenceDto? TakersPerson { get; set; }

    [JsonPropertyName("SetPiecePersonnelResponsibilityPerson")]
    public BridgeReferenceDto? PersonnelPerson { get; set; }

    [JsonPropertyName("SetPieceTacticResponsibilityPerson")]
    public BridgeReferenceDto? TacticPerson { get; set; }

    [JsonPropertyName("DoesManagerControlSetPieceTakers")]
    public bool? ManagerControlsTakers { get; set; }

    [JsonPropertyName("DoesManagerControlSetPiecePersonnel")]
    public bool? ManagerControlsPersonnel { get; set; }

    [JsonPropertyName("DoesManagerControlSetPieceTactic")]
    public bool? ManagerControlsTactic { get; set; }
}

/// <summary>Responsibility and the penalty takers: one read of the tactic's set-piece record.</summary>
internal sealed class BridgeSetPieceAdminDto
{
    [JsonPropertyName(TacticConstants.SetPieceResponsibility)]
    public BridgeSetPieceResponsibilitiesDto? Responsibility { get; set; }

    [JsonPropertyName(TacticConstants.SetPiecePenaltyTakers)]
    public List<BridgeSetPieceTakerDto>? PenaltyTakers { get; set; }
}

/// <summary>The takers of one kind of set piece, for the side the read was made with.</summary>
internal sealed class BridgeSetPieceTakersDto
{
    [JsonPropertyName(TacticConstants.SetPieceTakerList)]
    public List<BridgeSetPieceTakerDto>? Takers { get; set; }
}

/// <summary>Who the user's manager is and which first-team player is whom: the names the references need.</summary>
internal sealed class BridgePersonNameDto
{
    public string? Name { get; set; }
    public int? UniqueId { get; set; }
}
