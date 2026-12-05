using FootballManager.Domain.Scouting;

namespace FootballManager.Api.Responses.Scouting;

public class ScoutedPlayerListResponse
{
    public ScoutingSource Source { get; set; }
    public RecruitmentFocusResponse? Focus { get; set; }
    public FocusPool? Pool { get; set; }

    /// <summary>The search screen's state, for the player search.</summary>
    public PlayerSearchStatusResponse? Search { get; set; }

    /// <summary>The players listed here.</summary>
    public int Count { get; set; }

    /// <summary>How many the list holds; more than <see cref="Count"/> when a limit cut it short.</summary>
    public int Total { get; set; }

    /// <summary>With minMinutes: how many of the players read played that much (the list's players are the best of them).</summary>
    public int? Matching { get; set; }

    /// <summary>For a ranked search (minMinutes or sortBy): how many of its results were read to rank them; fewer than <see cref="Total"/> leaves the rest out.</summary>
    public int? Scanned { get; set; }

    /// <summary>The minutes cut-off the players were held to: minMinutes, or 450 when sorting by a per-90 rate or a percentage without it.</summary>
    public int? MinMinutes { get; set; }

    /// <summary>For a ranked search: how many of the best moved in the search between the ranking and the full read and were left out.</summary>
    public int? Moved { get; set; }

    public bool? HiddenDataMasked { get; set; }
    public List<ScoutedPlayerResponse> Players { get; set; } = [];
}
