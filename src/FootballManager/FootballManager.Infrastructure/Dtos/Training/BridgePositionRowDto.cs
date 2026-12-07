using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Training;

/// <summary>
/// A row of a player's training position dropdown: "as in matches" first, then a position (RowData, whose
/// PropertyValue is the position's mask) with its roles as ChildList.
/// </summary>
internal sealed class BridgePositionRowDto
{
    public BridgePositionRoleValueDto? RowData { get; set; }
    public List<BridgePositionRoleDto>? ChildList { get; set; }
}

internal sealed class BridgePositionRoleDto
{
    public string? DisplayValue { get; set; }
    public BridgePositionRoleValueDto? PropertyValue { get; set; }
}

internal sealed class BridgePositionRoleValueDto
{
    public ulong? Position { get; set; }
    public string? DisplayValue { get; set; }

    /// <summary>A position's mask (on its row), a role's mask (on its entry), 0 for "as in matches".</summary>
    public ulong? PropertyValue { get; set; }
}

internal sealed class BridgePositionListDto
{
    [JsonPropertyName(TrainingConstants.PositionRows)]
    public List<BridgePositionRowDto>? Rows { get; set; }
}
