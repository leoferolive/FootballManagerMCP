namespace FootballManager.Infrastructure.Dtos.Players;

/// <summary>One competition/scope entry of a player's BansOverview list.</summary>
internal sealed class BridgeBanOverviewDto
{
    public string? Reason { get; set; }
    public string? BanScopeString { get; set; }
    public string? Name { get; set; }
    public int? BanDuration { get; set; }
    public string? BanDurationString { get; set; }
    public bool? BanIsActive { get; set; }
    public int? BanCountCompleted { get; set; }
    public int? BanCountRemaining { get; set; }
    public int? BanCountTotal { get; set; }
    public int? BanTotalYellowCards { get; set; }
    public int? BanTotalRedCards { get; set; }
}
