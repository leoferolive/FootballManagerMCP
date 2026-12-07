namespace FootballManager.Domain.Matches;

/// <summary>Where a player stands in a match in progress.</summary>
public enum LivePlayerStatus
{
    OnPitch,

    /// <summary>A substitute who hasn't come on yet.</summary>
    Bench,

    /// <summary>Came off (substituted or injured) and is out of the match.</summary>
    SubbedOff,

    SentOff
}
