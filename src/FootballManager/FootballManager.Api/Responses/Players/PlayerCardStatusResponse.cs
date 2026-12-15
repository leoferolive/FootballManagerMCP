namespace FootballManager.Api.Responses.Players;

/// <summary>A squad player's accumulated yellow/red cards and proximity to a ban in one competition scope.</summary>
public class PlayerCardStatusResponse
{
    public string? Scope { get; set; }
    public int YellowCards { get; set; }
    public int RedCards { get; set; }
    public int? CardsToNextBan { get; set; }
    public int? BanThreshold { get; set; }

    /// <summary>Present when the player is one card away from a suspension.</summary>
    public string? Warning { get; set; }
}
