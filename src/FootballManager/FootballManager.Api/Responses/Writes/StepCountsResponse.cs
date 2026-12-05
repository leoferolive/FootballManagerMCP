namespace FootballManager.Api.Responses.Writes;

/// <summary>How many steps of a write are in each state; the same numbers as its summary line.</summary>
public class StepCountsResponse
{
    /// <summary>A dry run's steps: nothing was written.</summary>
    public int Planned { get; set; }

    public int Done { get; set; }
    public int Failed { get; set; }

    /// <summary>Not tried, because an earlier step failed or the request was cancelled.</summary>
    public int Skipped { get; set; }
}
