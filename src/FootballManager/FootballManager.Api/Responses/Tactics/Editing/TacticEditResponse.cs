using FootballManager.Api.Responses.Writes;

namespace FootballManager.Api.Responses.Tactics.Editing;

public class TacticEditResponse : PlannedWriteResponse
{
    /// <summary>The steps by state in one line, e.g. "3 Done, 1 Failed, 5 Skipped": read it before the details.</summary>
    public required string Summary { get; set; }

    public required StepCountsResponse Counts { get; set; }

    public int Slot { get; set; }

    /// <summary>False for a dry run: nothing was written.</summary>
    public bool Applied { get; set; }

    public List<TacticEditStepResponse> Steps { get; set; } = [];
    public List<string> Notes { get; set; } = [];
}
