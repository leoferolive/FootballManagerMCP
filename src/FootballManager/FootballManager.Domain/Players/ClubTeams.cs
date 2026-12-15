namespace FootballManager.Domain.Players;

/// <summary>The squads of the user's club that exist in the save.</summary>
public class ClubTeams
{
    public List<ClubTeam> Teams { get; set; } = [];

    /// <summary>Things the caller should know about the answer, e.g. a slot the game didn't answer for; null when none.</summary>
    public List<string>? Warnings { get; set; }
}
