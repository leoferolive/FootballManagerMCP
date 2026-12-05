namespace FootballManager.Domain.Players;

/// <summary>
/// Which foot a player favours, in the order of the game's own values (Footedness.PreferredFoot, 0-4). "Only" means
/// he barely uses the other foot.
/// </summary>
public enum PreferredFoot
{
    LeftOnly,
    Left,
    RightOnly,
    Right,
    Either
}
