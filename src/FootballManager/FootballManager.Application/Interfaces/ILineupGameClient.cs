namespace FootballManager.Application.Interfaces;

/// <summary>Reads how many places of the active tactic's starting eleven have a player. Never throws: what can't be read is null.</summary>
public interface ILineupGameClient
{
    /// <summary>
    /// How many of the eleven places hold a player (0 to 11), or null when the game didn't answer or didn't answer every
    /// place (so "empty" is never guessed). One small read of the active tactic's selection.
    /// </summary>
    Task<int?> CountSelectedAsync(CancellationToken cancellationToken = default);
}
