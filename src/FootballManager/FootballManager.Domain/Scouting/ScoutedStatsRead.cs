using FootballManager.Domain.Players;

namespace FootballManager.Domain.Scouting;

/// <summary>
/// The season numbers to read for the players of a scouting list: these stat groups (none: just each player's usage,
/// the minutes behind a cut-off), always with the usage. With <paramref name="WithContract"/> each player also comes with
/// his contract (the wage his club pays, the whole contract's wage, its end and his value), for the cost of a replacement.
/// </summary>
public sealed record ScoutedStatsRead(IReadOnlyCollection<PlayerStatGroup> Groups, bool WithContract = false);
