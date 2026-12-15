namespace FootballManager.Domain.Players;

/// <summary>The user's first-team squad, read live from the running game.</summary>
public class Squad
{
    public required string TeamName { get; set; }
    /// <summary>The team's FM id when a squad other than the first team was asked for (get_squad's squad); null for the first team.</summary>
    public int? TeamId { get; set; }

    /// <summary>The club slot of that squad (first, reserves, youth, ...); null for the default first team.</summary>
    public string? SquadKey { get; set; }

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
