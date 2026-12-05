namespace FootballManager.Api.Responses.Players;

public class SquadResponse
{
    public required string TeamName { get; set; }
    public bool HiddenDataMasked { get; set; }

    /// <summary>Left out when there's nothing to say, e.g. player ids asked for that aren't in the squad.</summary>
    public List<string>? Warnings { get; set; }
    public List<PlayerResponse> Players { get; set; } = [];
}
