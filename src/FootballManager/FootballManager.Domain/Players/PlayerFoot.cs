namespace FootballManager.Domain.Players;

/// <summary>A player's footedness: the foot he favours and how well he uses each, as the user's club knows it.</summary>
public class PlayerFoot
{
    /// <summary>Null when the game gives none, or when it contradicts the strengths (see the mapping).</summary>
    public PreferredFoot? Preferred { get; set; }

    /// <summary>As the game names it, in its display language, e.g. "Só Esquerdo".</summary>
    public string? Label { get; set; }

    /// <summary>How well he uses his left foot, 1-20; null when the game doesn't tell (it sends 0 for what it masks).</summary>
    public int? Left { get; set; }

    /// <summary>How well he uses his right foot, 1-20; null when the game doesn't tell.</summary>
    public int? Right { get; set; }
}
