namespace FootballManager.Domain.Teams;

/// <summary>A competition of the user's league or fixtures (or a player's league) with every team the game lists in it.</summary>
/// <param name="Warnings">What the game left out of the team list (rows without an id).</param>
/// <param name="Id">The game's id of the competition when known (a player's league); null for the user's own.</param>
public sealed record CompetitionTeams(string Name, List<KnownTeam> Teams, int? Id = null, List<string>? Warnings = null);
