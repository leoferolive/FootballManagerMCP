namespace FootballManager.Domain.Flow;

/// <summary>How far continue_game goes before it stops of its own accord (it always stops earlier at anything that needs attention).</summary>
public enum ContinueUntil
{
    /// <summary>One click of Continue, then settle and report.</summary>
    NextStep,

    /// <summary>Until a new message, a message that needs an answer, an unknown state, or the eve or day of a match.</summary>
    NextEvent,

    /// <summary>Until the eve of the user's next match (the day before it); never into the match.</summary>
    NextMatch,

    /// <summary>Until a date, as a ceiling: any stop condition above still stops it earlier.</summary>
    Date
}
