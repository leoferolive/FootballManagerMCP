namespace FootballManager.Api.Responses.Players;

/// <summary>An active suspension for a squad player.</summary>
public class PlayerSuspensionResponse
{
    public string? Scope { get; set; }
    /// <summary>The game's ban duration, raw; not yet confirmed live whether it is the whole ban or the matches still to serve.</summary>
    public int? BanLength { get; set; }

    /// <summary>The game's remaining count, raw; not yet confirmed live that it is the matches left.</summary>
    public int? CountRemaining { get; set; }

    public string? Duration { get; set; }
    public string? Reason { get; set; }
    public string? Description { get; set; }
}
