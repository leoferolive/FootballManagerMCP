namespace FootballManager.Api.Responses.Players;

public class SquadResponse
{
    public required string TeamName { get; set; }
    /// <summary>The team's FM id; only when a squad other than the first team was asked for.</summary>
    public int? TeamId { get; set; }

    /// <summary>The club slot of the squad (first, reserves, youth, ...); only when a squad other than the first team was asked for.</summary>
    public string? SquadKey { get; set; }
    public bool HiddenDataMasked { get; set; }

    /// <summary>Left out when there's nothing to say, e.g. player ids asked for that aren't in the squad.</summary>
    public List<string>? Warnings { get; set; }
    /// <summary>Squad registration window and counts per competition; only with includeRegistration.</summary>
    public List<CompetitionRegistrationResponse>? Registrations { get; set; }

    public List<PlayerResponse> Players { get; set; } = [];

    /// <summary>The club's players on loan at other clubs, same shape as players plus loanClub; only with includeLoanedOut.</summary>
    public List<PlayerResponse>? LoanedOut { get; set; }
}
