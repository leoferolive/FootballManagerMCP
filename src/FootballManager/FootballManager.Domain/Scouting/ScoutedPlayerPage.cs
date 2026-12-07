namespace FootballManager.Domain.Scouting;

/// <summary>The players read from a scouting list, and how many it holds in all.</summary>
public class ScoutedPlayerPage
{
    public List<ScoutedPlayer> Players { get; set; } = [];

    /// <summary>The list's size; more than <see cref="Players"/> when only its first players were read.</summary>
    public int Total { get; set; }

    /// <summary>For a read by place: how many of the places no longer held the player expected there and he couldn't be found by his id either.</summary>
    public int Moved { get; set; }

    /// <summary>The search screen's state, for the player search.</summary>
    public PlayerSearchStatus? Search { get; set; }

    /// <summary>Things the caller should know about the answer, e.g. players the game sent without a name; null when none.</summary>
    public List<string>? Warnings { get; set; }
}
