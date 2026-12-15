namespace FootballManager.Domain.Teams;

/// <summary>
/// How the game's opposition report expects a team to play: its tactical style and team instructions in and out of
/// possession, and its manager's preferences.
/// </summary>
public class ExpectedTactics
{
    /// <summary>The style's name and the game's description of it: its text, in its language.</summary>
    public string? Style { get; set; }

    public string? StyleDescription { get; set; }

    /// <summary>The game's instruction keys: the preset of the expected style, the same for every team given that style.</summary>
    public List<string> InPossessionInstructions { get; set; } = [];

    public List<string> OutOfPossessionInstructions { get; set; } = [];

    public ManagerProfile? Manager { get; set; }
}
