using FootballManager.Domain.Tactics.Editing;
using FootballManager.Domain.Writes;

namespace FootballManager.Domain.Training;

/// <summary>A set_training plan, or its outcome once applied.</summary>
public class TrainingChanges
{
    public bool Applied { get; set; }
    public List<PlayerTrainingChange> Players { get; set; } = [];
    public List<SessionChange> Sessions { get; set; } = [];

    /// <summary>What didn't go as planned, e.g. the game stopping partway.</summary>
    public List<string> Notes { get; set; } = [];

    /// <summary>The changes (each focus, intensity and session) by how they ended; a plan's are all Planned.</summary>
    public StepCounts Counts => StepCounts.Of(Changes().Select(Status));

    /// <summary>The counts in one line, e.g. "3 Done, 1 Failed, 5 Skipped".</summary>
    public string Summary => Counts.Describe();

    private IEnumerable<OptionChange> Changes()
    {
        return Players.SelectMany(player => new[] { player.Focus, player.Intensity }).OfType<OptionChange>()
            .Concat(Sessions.Select(session => session.Change));
    }

    // Sent and read back as not shown is a failure too; sent and not read back (a cancelled read) counts as done.
    private EditStepStatus Status(OptionChange change)
    {
        if (!Applied)
        {
            return EditStepStatus.Planned;
        }

        if (change.Refused || (change.Sent && change.Done == false))
        {
            return EditStepStatus.Failed;
        }

        return change.Sent ? EditStepStatus.Done : EditStepStatus.Skipped;
    }
}
