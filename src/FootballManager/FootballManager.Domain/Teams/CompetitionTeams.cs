namespace FootballManager.Domain.Teams;

/// <summary>A competition of the user's league or fixtures with every team the game lists in it.</summary>
public sealed record CompetitionTeams(string Name, List<KnownTeam> Teams);
