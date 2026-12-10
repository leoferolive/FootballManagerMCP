namespace FootballManager.Infrastructure.Dtos.Scouting;

/// <summary>The filter editor's add-condition list: options, some in groups (a category, a sub-category).</summary>
internal sealed class BridgeConditionOptionsDto
{
    public List<BridgeFilterItemDto> PossibleConditions { get; set; } = [];
}
