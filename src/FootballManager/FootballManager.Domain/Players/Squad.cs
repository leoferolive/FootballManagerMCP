namespace FootballManager.Domain.Players;

/// <summary>The user's first-team squad, read live from the running game.</summary>
public class Squad
{
    public required string TeamName { get; set; }
    public List<Player> Players { get; set; } = [];

    /// <summary>Squad registration window and counts per competition the club enters; null unless asked for (includeRegistration).</summary>
    public List<CompetitionRegistration>? Registrations { get; set; }

    /// <summary>The club's players on loan at other clubs; null unless asked for (includeLoanedOut).</summary>
    public List<Player>? LoanedOut { get; set; }

    /// <summary>True when hidden data was asked for but the game masked all of it (no In-Game Editor).</summary>
    public bool HiddenDataMasked { get; set; }

    /// <summary>Things the caller should know about the answer, e.g. player ids asked for that aren't in the squad; null when none.</summary>
    public List<string>? Warnings { get; set; }
}
