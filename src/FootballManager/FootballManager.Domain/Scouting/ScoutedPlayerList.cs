namespace FootballManager.Domain.Scouting;

/// <summary>Players from one of the user's scouting lists, best graded first.</summary>
public class ScoutedPlayerList
{
    public ScoutingSource Source { get; set; }

    /// <summary>The focus the players come from, when <see cref="Source"/> is a focus.</summary>
    public RecruitmentFocus? Focus { get; set; }

    /// <summary>Which of the focus's players, when <see cref="Source"/> is a focus.</summary>
    public FocusPool? Pool { get; set; }

    /// <summary>The game's player search as its screen holds it, when <see cref="Source"/> is the search.</summary>
    public PlayerSearchStatus? Search { get; set; }

    /// <summary>How many players the list holds; more than <see cref="Players"/> when a limit cut it short.</summary>
    public int Total { get; set; }

    /// <summary>How many players passed the minutes cut-off, of those read; null without one.</summary>
    public int? Matching { get; set; }

    /// <summary>
    /// For a ranked search, how many of its results were read to rank them (the first ones in the search's order, up to
    /// <c>ScoutingService.SearchScanLimit</c>); null otherwise. Fewer than <see cref="Total"/> means the ranking leaves out the rest.
    /// </summary>
    public int? Scanned { get; set; }

    /// <summary>Things the caller should know about the answer, e.g. players the game sent without a name; null when none.</summary>
    public List<string>? Warnings { get; set; }

    /// <summary>The minutes cut-off the players were held to: the one asked for, or the default floor a sort by a rate gets; null without one.</summary>
    public int? MinMinutes { get; set; }

    /// <summary>For a ranked search: how many of the best moved in the search between the ranking and the full read, and were left out.</summary>
    public int? Moved { get; set; }

    public List<ScoutedPlayer> Players { get; set; } = [];

    /// <summary>True when hidden data was asked for but the game masked all of it (no In-Game Editor).</summary>
    public bool HiddenDataMasked { get; set; }
}
