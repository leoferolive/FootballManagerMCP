namespace FootballManager.Infrastructure.Dtos.Teams;

/// <summary>A suspension in one competition scope; the player is read through the ban's path.</summary>
internal sealed class BridgeBanDto
{
    public string? ActiveBanReason { get; set; }
    public int? ActiveBanMatchesRemaining { get; set; }
    public BridgeBanScopeDto? BanScope { get; set; }
}
