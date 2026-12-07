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

    /// <summary>The changes (each focus, intensity, out-of-possession role and session) by how they ended; a plan's are all Planned.</summary>
    public StepCounts Counts => StepCounts.Of(Changes().Select(Status));

    /// <summary>The counts in one line, e.g. "3 Done, 1 Failed, 5 Skipped".</summary>
    public string Summary => Counts.Describe();

    /// <summary>Each focus, intensity and session change, in the order they're sent.</summary>
    public IEnumerable<OptionChange> Changes()
    {
        return Players.SelectMany(player => new[] { player.Focus, player.Intensity, player.OutOfPossessionRole, player.PositionRole }).OfType<OptionChange>()
            .Concat(Sessions.Select(session => session.Change));
    }

    // A refusal is a failure, and a change never sent is skipped whatever the game shows (a player already resting
    // matches a rest asked for). For the ones sent, what the game shows settles it; failing that, a write the game
    // didn't answer, or that it took but doesn't show (yet) or that couldn't be read back as the game stopped answering,
    // is unknown; sent and not read back because the client cancelled the read counts as done.
    private EditStepStatus Status(OptionChange change)
    {
        if (!Applied)
        {
            return EditStepStatus.Planned;
        }

        if (change.Refused)
        {
            return EditStepStatus.Failed;
        }

        if (!change.Sent && !change.Unanswered)
        {
            return EditStepStatus.Skipped;
        }

        if (change.Done == true)
        {
            return EditStepStatus.Done;
        }

        if (change.Unanswered || change.Unconfirmed || (change.Sent && change.Done == false))
        {
            return EditStepStatus.Unknown;
        }

        return EditStepStatus.Done;
    }
}
