using FootballManager.Domain.Writes;

namespace FootballManager.Domain.Scouting;

/// <summary>Scouts sent to watch a team's players, one assignment each, or planned by a dry run.</summary>
public class TeamScoutingChange
{
    /// <summary>False for a dry run, which only checks.</summary>
    public bool Applied { get; set; }

    public int TeamId { get; set; }
    public required string TeamName { get; set; }

    /// <summary>The scouting budget and spending before the scouts are sent.</summary>
    public ScoutingBudget? Budget { get; set; }

    /// <summary>The players sent a scout (or who would be), each with the menu entry picked for him.</summary>
    public List<PlayerScoutingChange> Players { get; set; } = [];

    /// <summary>Players left out: already watched, or the game doesn't offer what was asked for them.</summary>
    public List<SkippedPlayer> Skipped { get; set; } = [];

    /// <summary>What stopped the run before the end, when something did.</summary>
    public List<string> Notes { get; set; } = [];

    /// <summary>When the run stopped on a player the game refused: 1, else 0. He isn't in Players.</summary>
    public int Failed { get; set; }

    /// <summary>When the run stopped on a player the game stopped answering for, before it said whether it took: 1, else 0. He isn't in Players.</summary>
    public int Unknown { get; set; }

    /// <summary>The players after the one the run stopped at (or after a cancel), who weren't tried. They aren't in Players either.</summary>
    public int NotSent { get; set; }

    /// <summary>
    /// The players by how they ended: sent (or, in a dry run, planned), refused, unknown (not answered, or sent and
    /// not shown afterwards), and not tried. A player is a step; not <c>Skipped</c>, which is the list of players left
    /// out when planning.
    /// </summary>
    public StepCounts Counts => new()
    {
        Planned = Applied ? 0 : Players.Count,
        Done = Players.Count(player => player.Applied && !player.Unconfirmed),
        Failed = Failed,
        Unknown = Unknown + Players.Count(player => player.Unconfirmed),
        NotSent = NotSent
    };

    /// <summary>The counts in one line, e.g. "3 Done, 1 Failed, 5 Skipped".</summary>
    public string Summary => Counts.Describe();
}
