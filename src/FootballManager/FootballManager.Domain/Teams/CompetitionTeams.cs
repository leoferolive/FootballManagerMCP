namespace FootballManager.Domain.Teams;

/// <summary>A competition of the user's league or fixtures (or a player's league) with every team the game lists in it.</summary>
/// <param name="Id">The game's id of the competition when known (a player's league); null for the user's own.</param>
public sealed record CompetitionTeams(string Name, List<KnownTeam> Teams, int? Id = null);
