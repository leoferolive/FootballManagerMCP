namespace FootballManager.Api.Responses.Writes;

/// <summary>How many steps of a write are in each state; the same numbers as its summary line.</summary>
public class StepCountsResponse
{
    /// <summary>A dry run's steps: nothing was written.</summary>
    public int Planned { get; set; }

    public int Done { get; set; }

    /// <summary>Known not to be applied: the game refused them, or holds something else.</summary>
    public int Failed { get; set; }

    /// <summary>Sent, but the game stopped answering or didn't show the change: they may or may not be applied.</summary>
    public int Unknown { get; set; }

    /// <summary>Not tried, because an earlier step failed or the request was cancelled (in a dry run, can't be applied).</summary>
    public int Skipped { get; set; }

    /// <summary>Asked for, but the game already holds it: nothing was written.</summary>
    public int Unchanged { get; set; }

    /// <summary>For scout_team, offer_trials and end_trials: the players not tried after the one the run stopped at.</summary>
    public int NotSent { get; set; }
}
