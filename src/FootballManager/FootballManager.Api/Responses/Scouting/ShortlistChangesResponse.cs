using FootballManager.Api.Responses.Writes;

namespace FootballManager.Api.Responses.Scouting;

public class ShortlistChangesResponse : PlannedWriteResponse
{
    /// <summary>The players by state in one line, e.g. "3 Done, 1 Failed, 5 NotSent": read it before the details.</summary>
    public required string Summary { get; set; }

    public required StepCountsResponse Counts { get; set; }

    public bool Applied { get; set; }

    /// <summary>The players added, or who would be on a dry run.</summary>
    public int Count { get; set; }

    /// <summary>The game's menu entry for the first player, in its display language: the same list and duration for all.</summary>
    public string? Choice { get; set; }

    /// <summary>What the game asks the user to confirm, for the first player, when it asks.</summary>
    public string? Confirmation { get; set; }

    public List<ShortlistedPlayerResponse> Players { get; set; } = [];
    public List<SkippedPlayerResponse>? Skipped { get; set; }

    /// <summary>Ids found in no list the tools reach players through.</summary>
    public List<int>? NotFound { get; set; }

    public List<string>? Notes { get; set; }
}
