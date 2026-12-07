namespace FootballManager.Api.Requests.History;

public class PlayerHistoryRequest
{
    /// <summary>FM ids of the players (repeat the parameter), 1 to 10.</summary>
    public List<int> Players { get; set; } = [];

    /// <summary>How many seasons to give, newest first (a year counts once however many clubs the player had in it), 1 to 10; 3 when left out.</summary>
    public int? Seasons { get; set; }

    /// <summary>True (the default) gives each season's league line only; false adds a line per kind of competition (league, cup, continental, all together).</summary>
    public bool LeagueOnly { get; set; } = true;
}
