using FootballManager.Domain.Tactics.Editing;

namespace FootballManager.Domain.Writes;

/// <summary>
/// How many steps of a write ended in each state: what a client reads first to learn whether an edit went through
/// whole. Planned is a dry run's; the others are an applied write's.
/// </summary>
public class StepCounts
{
    public int Planned { get; set; }
    public int Done { get; set; }
    public int Failed { get; set; }

    /// <summary>Not tried, because an earlier step failed or the request was cancelled.</summary>
    public int Skipped { get; set; }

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
        Add(Skipped, nameof(Skipped));

        return parts.Count == 0 ? "No steps" : string.Join(", ", parts);
    }
}
