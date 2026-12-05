using FootballManager.Domain.Writes;

namespace FootballManager.Domain.Scouting;

/// <summary>Trials offered or ended through the players' menus in the game, or planned by a dry run.</summary>
public class TrialChanges
{
    /// <summary>False for a dry run, which only checks.</summary>
    public bool Applied { get; set; }

    /// <summary>For trials offered: how long each lasts, in weeks.</summary>
    public int? Weeks { get; set; }

    /// <summary>The players changed (or who would be), each with the menu entry picked for him.</summary>
    public List<PlayerScoutingChange> Players { get; set; } = [];

    /// <summary>Players left out: the game doesn't offer the change for them now, or warns against it.</summary>
    public List<SkippedPlayer> Skipped { get; set; } = [];

    /// <summary>Ids found in none of the lists the tools can reach a player through.</summary>
    public List<int> NotFound { get; set; } = [];

    /// <summary>What stopped the run before the end, or what the game didn't show after a change.</summary>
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
