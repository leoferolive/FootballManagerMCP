using FootballManager.Api.Responses.Matches;
using FootballManager.Api.Responses.Messages;
using FootballManager.Api.Responses.Writes;

namespace FootballManager.Api.Responses.Flow;

/// <summary>Where the game's flow stands: what continue_game decides on.</summary>
public class FlowSnapshotResponse
{
    public DateOnly? Date { get; set; }

    /// <summary>The Continue button's state in the game's words ("CanContinue", "Processing"...).</summary>
    public string? State { get; set; }

    public bool? Processing { get; set; }
    public int? Unread { get; set; }

    /// <summary>Messages waiting for an answer: the game blocks Continue on them.</summary>
    public int? MustRespond { get; set; }

    /// <summary>The user's next match date; absent when there is none or it couldn't be read.</summary>
    public DateOnly? NextMatch { get; set; }

    /// <summary>True when the game says the user's team has no match ahead.</summary>
    public bool? NoMatchAhead { get; set; }

    public bool? LiveMatch { get; set; }
}

public class ContinueGameResponse : PlannedWriteResponse
{
    /// <summary>The steps in one line, e.g. "1 Planned" (a dry run that would press) or "4 Done": read it before the details.</summary>
    public required string Summary { get; set; }

    public required StepCountsResponse Counts { get; set; }

    public bool Applied { get; set; }
    public required string Until { get; set; }
    public DateOnly? TargetDate { get; set; }
    public int MaxPresses { get; set; }

    /// <summary>The game when the call began.</summary>
    public required FlowSnapshotResponse Before { get; set; }

    /// <summary>The game after the last click settled; for a dry run, the same as before.</summary>
    public required FlowSnapshotResponse After { get; set; }

    /// <summary>Clicks sent (a dry run sends none).</summary>
    public int Presses { get; set; }

    /// <summary>Why it stopped; for a dry run that would press, "None" and stopDetail says where it would stop.</summary>
    public required string StoppedBecause { get; set; }

    public string? StopDetail { get; set; }

    /// <summary>Messages that arrived while advancing, oldest first.</summary>
    public List<InboxMessageResponse>? NewMessages { get; set; }

    /// <summary>The user's matches played in the days advanced.</summary>
    public List<MatchSummaryResponse>? Results { get; set; }

    public List<string>? Notes { get; set; }

    /// <summary>What the user should act on, e.g. the next match (today or tomorrow) has no starting eleven selected: apply it again with set_tactic.</summary>
    public List<string>? Warnings { get; set; }
}
