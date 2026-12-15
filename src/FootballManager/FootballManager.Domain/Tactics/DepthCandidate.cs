using FootballManager.Domain.Players;

namespace FootballManager.Domain.Tactics;

/// <summary>One squad player ranked for a tactical position and role, with his fitness and availability.</summary>
public class DepthCandidate
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }

    /// <summary>0-20, the game's stars (20 = five).</summary>
    public required Rating Rating { get; set; }

    /// <summary>The player as get_squad reads him (condition, sharpness, injury, statuses); null when he isn't in the squad read.</summary>
    public Player? Player { get; set; }

    public bool IsStarter { get; set; }

    /// <summary>The starting eleven slot index (0-10) the player holds, when in the starting lineup.</summary>
    public int? LineupIndex { get; set; }
}
