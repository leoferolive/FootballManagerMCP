using FootballManager.Api.Responses.Writes;

namespace FootballManager.Api.Responses.Training;

public class TrainingChangesResponse : PlannedWriteResponse
{
    /// <summary>The changes by state in one line, e.g. "3 Done, 1 Failed, 5 Skipped": read it before the details.</summary>
    public required string Summary { get; set; }

    public required StepCountsResponse Counts { get; set; }

    public bool Applied { get; set; }
    public List<PlayerTrainingChangeResponse> Players { get; set; } = [];
    public List<SessionChangeResponse> Sessions { get; set; } = [];
    public List<string>? Notes { get; set; }
}
