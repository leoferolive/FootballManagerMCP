namespace FootballManager.Domain.Teams;

/// <summary>An injured player of a team's injury list. The texts are the game's, in its language.</summary>
public class InjuredPlayer
{
    public int? PlayerId { get; set; }
    public string? Name { get; set; }

    /// <summary>The game's position text; not a key.</summary>
    public string? Positions { get; set; }

    public string? Injury { get; set; }

    /// <summary>Days until the expected return (the number to compare), and the game's text for it.</summary>
    public int? ReturnDays { get; set; }

    public string? Return { get; set; }
}
