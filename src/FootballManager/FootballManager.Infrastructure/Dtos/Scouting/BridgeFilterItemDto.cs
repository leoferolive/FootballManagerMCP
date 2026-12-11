namespace FootballManager.Infrastructure.Dtos.Scouting;

/// <summary>A value a search rule can take: its label and the game's id for it (a position mask, an age, a grade).</summary>
internal sealed class BridgeFilterItemDto
{
    public string? Name { get; set; }

    // Role masks use all 64 bits, "any" is often 2^32 - 1.
    public decimal? Id { get; set; }

    // A value that groups others (a continent, a nation) carries its own fields in RowData and its values in ChildList.
    public BridgeFilterItemDto? RowData { get; set; }
    public List<BridgeFilterItemDto>? ChildList { get; set; }

    // A condition option's own record (its text and id), sent back as it is when the option is added.
    public System.Text.Json.JsonElement? PropertyValue { get; set; }
}
