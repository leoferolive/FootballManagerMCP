namespace FootballManager.Infrastructure.Dtos.Teams;

/// <summary>A count under the game's display label (its text, in its language).</summary>
internal sealed class BridgeLabelCountDto
{
    public string? DisplayValue { get; set; }
    public double? PropertyValue { get; set; }
}
