namespace FootballManager.Domain.Training;

/// <summary>A training setting's change: what it was, what it's set to, and once sent whether the game shows it.</summary>
public class OptionChange
{
    public TrainingOption? From { get; set; }
    public TrainingOption? To { get; set; }

    /// <summary>Set once applied: the setting read back from the game equals To.</summary>
    public bool? Done { get; set; }

    /// <summary>Set while applying: the game took the write.</summary>
    public bool Sent { get; set; }

    /// <summary>Set while applying: the game refused the write, which ends the run. It is known not to be applied.</summary>
    public bool Refused { get; set; }

    /// <summary>Set while applying: the game stopped answering to the write, which ends the run. Whether it took isn't known.</summary>
    public bool Unanswered { get; set; }

    /// <summary>Set while applying: the game took the write, but stopped answering before it could be read back. Whether it shows isn't known.</summary>
    public bool Unconfirmed { get; set; }
}
