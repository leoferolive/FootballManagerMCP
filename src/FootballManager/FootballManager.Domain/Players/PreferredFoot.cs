namespace FootballManager.Domain.Players;

/// <summary>
/// Which foot a player favours, in the order of the game's own values (Footedness.PreferredFoot, 0-4). "Only" means
/// he barely uses the other foot. The order was inferred from the labels on FM27 27.1.1 (the game lists no enum for it
/// in /enums); the mapping checks it against the strengths and drops a preferred foot they contradict, silently.
/// </summary>
public enum PreferredFoot
{
    LeftOnly,
    Left,
    RightOnly,
    Right,
    Either
}
