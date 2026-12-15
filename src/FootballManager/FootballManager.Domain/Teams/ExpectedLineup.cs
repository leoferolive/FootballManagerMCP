namespace FootballManager.Domain.Teams;

/// <summary>
/// The line-up the game expects a team to play next, as its opposition report predicts it: the shape, each player's
/// position, and their role and duty in and out of possession.
/// </summary>
public class ExpectedLineup
{
    /// <summary>The game's shape name (its text, a label only).</summary>
    public string? Formation { get; set; }

    /// <summary>The game's one-line note on how the team sets up, in its words.</summary>
    public string? Summary { get; set; }

    public List<ExpectedPlayer> Players { get; set; } = [];
}
