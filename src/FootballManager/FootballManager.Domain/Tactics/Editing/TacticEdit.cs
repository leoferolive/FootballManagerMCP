using FootballManager.Domain.Writes;

namespace FootballManager.Domain.Tactics.Editing;

/// <summary>A tactic edit: the steps it takes, in order, and what they did or would do.</summary>
public class TacticEdit
{
    public int Slot { get; set; }

    /// <summary>False for a dry run, which only plans.</summary>
    public bool Applied { get; set; }

    public List<TacticEditStep> Steps { get; set; } = [];

    /// <summary>What the reader should know about the edit's effects, e.g. a style resetting the instructions.</summary>
    public List<string> Notes { get; set; } = [];

    public StepCounts Counts => StepCounts.Of(Steps.Select(step => step.Status));

    /// <summary>The counts in one line, e.g. "3 Done, 1 Failed, 5 Skipped".</summary>
    public string Summary => Counts.Describe();

    /// <summary>Whether any step has reached the game: done, or sent without an answer (unknown).</summary>
    public bool AnyWritten => Counts.AnyWritten;
}
