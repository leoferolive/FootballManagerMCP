namespace FootballManager.Domain.Players;

/// <summary>
/// A family of the numbers the game keeps for a player's season, mostly per 90 minutes. Asking for any group also
/// gives <see cref="Usage"/>, so a per-90 figure always comes with the minutes behind it.
/// </summary>
public enum PlayerStatGroup
{
    /// <summary>Appearances and minutes: what the other numbers are worth. Always added, never asked for on its own.</summary>
    Usage,
    Shooting,
    Creating,
    Passing,
    Defending,
    Pressing,
    Aerial,
    Physical,
    Goalkeeping
}
