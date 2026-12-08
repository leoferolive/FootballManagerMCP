namespace FootballManager.Domain.Flow;

/// <summary>How far continue_game goes before it stops of its own accord (it always stops earlier at anything that needs attention).</summary>
public enum ContinueUntil
{
    /// <summary>One click of Continue, then settle and report.</summary>
    NextStep,

    /// <summary>Until a new message, a message that needs an answer, an unknown state, or match day.</summary>
    NextEvent,

    /// <summary>Until the user's match day (stops there without pressing); ordinary new messages don't stop it.</summary>
    NextMatch,

    /// <summary>Until a date, as a ceiling: any stop condition above still stops it earlier.</summary>
    Date
}
