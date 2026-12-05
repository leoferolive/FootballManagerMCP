using FootballManager.Domain.Players;

namespace FootballManager.Domain.Scouting;

/// <summary>
/// The season numbers to read for the players of a scouting list: these stat groups (none: just each player's usage,
/// the minutes behind a cut-off), always with the usage.
/// </summary>
public sealed record ScoutedStatsRead(IReadOnlyCollection<PlayerStatGroup> Groups);
