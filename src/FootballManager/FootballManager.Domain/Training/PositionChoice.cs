namespace FootballManager.Domain.Training;

/// <summary>A position a player's individual training can take, with the in-possession roles it offers.</summary>
public class PositionChoice
{
    /// <summary>The position's FM code ("DR").</summary>
    public string Position { get; set; } = string.Empty;

    /// <summary>The position as the game words it ("Defesa (Direito)").</summary>
    public string Label { get; set; } = string.Empty;

    public List<RoleChoice> Roles { get; set; } = [];
}

/// <summary>An in-possession role a training position offers: the game's key ("InvertedFullBack") and its label.</summary>
public class RoleChoice
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}
