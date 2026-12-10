using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Tactics;

internal sealed class BridgeRoutineOptionDto
{
    public BridgeRoutineOptionRowDto? RowData { get; set; }
    public bool? Disabled { get; set; }
}

internal sealed class BridgeRoutineOptionRowDto
{
    public string? DisplayValue { get; set; }
}

internal sealed class BridgeRoutineInstructionValueDto
{
    public int? SetPieceInstruction { get; set; }
}

internal sealed class BridgeRoutineInstructionDto
{
    public string? DisplayValue { get; set; }
    public BridgeRoutineInstructionValueDto? PropertyValue { get; set; }
}

/// <summary>A spot of a routine: its rank in the category, its name on the pitch, who fills it now and its instruction.</summary>
internal sealed class BridgeRoutineSpotDto
{
    public int Index { get; set; }
    public string? Name { get; set; }
    public BridgeReferenceDto? Player { get; set; }
    public BridgeRoutineInstructionDto? SetPieceInstruction { get; set; }
    public List<BridgeRoutineOptionDto>? SetPieceInstructionOptionsList { get; set; }
}

internal sealed class BridgeRoutineCategoryDto
{
    public int SetPieceCategoryType { get; set; }
    public List<BridgeRoutineSpotDto>? SetPieceCategoryInstructionList { get; set; }
}

/// <summary>One routine, read as the record's properties by path under CurrentSetPieceRoutine.</summary>
internal sealed class BridgeSetPieceRoutineDto
{
    [JsonPropertyName(TacticConstants.SetPieceRoutine + ".SetPieceRoutineName")]
    public string? Name { get; set; }

    [JsonPropertyName(TacticConstants.SetPieceRoutine + ".SetPieceRoutineEffectiveness")]
    public int? Effectiveness { get; set; }

    [JsonPropertyName(TacticConstants.SetPieceRoutine + ".SetPieceRoutineCount")]
    public int? Count { get; set; }

    [JsonPropertyName(TacticConstants.SetPieceRoutine + ".SetPieceMaxRoutines")]
    public int? Max { get; set; }

    [JsonPropertyName(TacticConstants.SetPieceRoutine + ".SetPieceTaker")]
    public BridgeReferenceDto? Taker { get; set; }

    [JsonPropertyName(TacticConstants.SetPieceRoutine + ".InTheBoxList")]
    public List<BridgeRoutineCategoryDto>? InTheBox { get; set; }

    [JsonPropertyName(TacticConstants.SetPieceRoutine + ".OutTheBoxList")]
    public List<BridgeRoutineCategoryDto>? OutOfTheBox { get; set; }
}

/// <summary>What an add needs: the kind's tactical type and the people the game lets a person reference be taken from.</summary>
internal sealed class BridgeSetPieceAddDto
{
    [JsonPropertyName(TacticConstants.SetPieceTacticalType)]
    public int? TacticalType { get; set; }

    [JsonPropertyName(TacticConstants.SetPiecePenaltyTakers)]
    public List<BridgeSetPieceTakerDto>? PenaltyTakers { get; set; }

    [JsonPropertyName(TacticConstants.SetPiecePenaltyCandidates)]
    public List<BridgeReferenceDto>? PenaltyCandidates { get; set; }
}
