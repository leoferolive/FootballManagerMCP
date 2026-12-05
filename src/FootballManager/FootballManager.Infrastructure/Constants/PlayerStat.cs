namespace FootballManager.Infrastructure.Constants;

/// <summary>One number a stat group gives: its name in the answer and the player property it comes from.</summary>
/// <param name="Name">The stat's name in the answer.</param>
/// <param name="Path">The player property: a total to divide by the minutes when <paramref name="PerNinety"/>, else the value as the game keeps it.</param>
/// <param name="PerNinety">The game's own per-90 figure is total ÷ minutes × 90, zeroed below 72 minutes; worked out from the total instead.</param>
internal sealed record PlayerStat(string Name, string Path, bool PerNinety = false);
