namespace FootballManager.Domain.Players;

/// <summary>
/// A family of the numbers the game keeps for a player's season, mostly per 90 minutes. Asking for any group also
/// gives the player's <see cref="PlayerUsage"/>, so a per-90 figure always comes with the minutes behind it.
/// </summary>
public enum PlayerStatGroup
{
    Shooting,
    Creating,
    Passing,
    Defending,
    Pressing,
    Aerial,
    Physical,
    Goalkeeping,
    Discipline
}
