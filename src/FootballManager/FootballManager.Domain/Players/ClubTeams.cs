namespace FootballManager.Domain.Players;

/// <summary>The squads of the user's club that exist in the save.</summary>
public class ClubTeams
{
    public List<ClubTeam> Teams { get; set; } = [];

    /// <summary>Things the caller should know about the answer, e.g. a slot the game didn't answer for; null when none.</summary>
    public List<string>? Warnings { get; set; }

    /// <summary>How many of the club's squads the game left without an id or a name: those are missing from <see cref="Teams"/>,
    /// so the list is not the whole club and a squad not found in it may still exist.</summary>
    public int Unread { get; set; }

    /// <summary>The keys ("youth1", "youth2", "reserves") whose team couldn't be looked up: a squad asked for by one of them may exist
    /// under a team&lt;id&gt; key, so it isn't known to be missing.</summary>
    public List<string> UnresolvedKeys { get; set; } = [];
}
