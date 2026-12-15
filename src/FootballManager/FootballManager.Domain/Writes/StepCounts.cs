namespace FootballManager.Domain.Writes;

/// <summary>
/// How many steps of a write ended in each state: what a client reads first to learn whether an edit went through
/// whole. Planned is a dry run's; the others are an applied write's.
/// </summary>
public class StepCounts
{
    public int Planned { get; set; }
    public int Done { get; set; }

    /// <summary>Known not to be applied: the game refused them, or holds something else.</summary>
    public int Failed { get; set; }

    /// <summary>Sent, but the game stopped answering or didn't show the change: they may or may not be applied.</summary>
    public int Unknown { get; set; }

    /// <summary>Not tried, because an earlier step failed or the request was cancelled.</summary>
    public int Skipped { get; set; }

    /// <summary>Asked for, but already held by the game: nothing was written.</summary>
    public int Unchanged { get; set; }

    /// <summary>For team-wide changes (a player is a step): the players not tried after the one the run stopped at.</summary>
    public int NotSent { get; set; }

    /// <summary>Whether anything reached the game: a step done, or one that may have been (unknown).</summary>
    public bool AnyWritten => Done + Unknown > 0;

    public static StepCounts Of(IEnumerable<EditStepStatus> statuses)
    {
        var counts = new StepCounts();

        foreach (var status in statuses)
        {
            switch (status)
            {
                case EditStepStatus.Planned:
                    counts.Planned++;
                    break;
                case EditStepStatus.Done:
                    counts.Done++;
                    break;
                case EditStepStatus.Failed:
                    counts.Failed++;
                    break;
                case EditStepStatus.Unknown:
                    counts.Unknown++;
                    break;
                case EditStepStatus.Unchanged:
                    counts.Unchanged++;
                    break;
                default:
                    counts.Skipped++;
                    break;
            }
        }

        return counts;
    }

    /// <summary>The counts as one line, leaving out the states no step is in: "3 Done, 1 Failed, 5 Skipped".</summary>
    public string Describe()
    {
        var parts = new List<string>();

        void Add(int count, string state)
        {
            if (count > 0)
            {
                parts.Add($"{count} {state}");
            }
        }

        Add(Planned, nameof(Planned));
        Add(Done, nameof(Done));
        Add(Failed, nameof(Failed));
        Add(Unknown, nameof(Unknown));
        Add(Skipped, nameof(Skipped));
        Add(Unchanged, nameof(Unchanged));
        Add(NotSent, nameof(NotSent));

        return parts.Count == 0 ? "No steps" : string.Join(", ", parts);
    }
}
