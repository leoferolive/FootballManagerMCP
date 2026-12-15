using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Players;

public class PlayerResponse
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }
    /// <summary>Positions as the game labels them, in its display language, e.g. "D/DA (E)".</summary>
    public string? Positions { get; set; }

    /// <summary>Every position he can play as FM's English codes (GK, DL, WBL, ...), whatever the game's language.</summary>
    public List<string>? PositionCodes { get; set; }

    /// <summary>The foot he favours, with how well he uses each; left out when unknown.</summary>
    public PlayerFootResponse? Foot { get; set; }

    public string? BestRole { get; set; }
    public string? Personality { get; set; }
    public string? Morale { get; set; }
    public int? Condition { get; set; }
    public int? MatchSharpness { get; set; }
    public bool IsInjured { get; set; }
    public double? AverageRating { get; set; }

    /// <summary>The statuses the game shows for them; null when there are none.</summary>
    public List<PlayerStatusResponse>? Statuses { get; set; }

    /// <summary>Only sent when true: he is on loan at the club from another one.</summary>
    public bool? IsOnLoanIn { get; set; }

    /// <summary>The other squads of the club this player is also in (keys as in get_club_teams); only with get_squad's squad, and when he is in another.</summary>
    public List<string>? AlsoInSquads { get; set; }

    /// <summary>Squad registration status per competition; only with includeRegistration (null when empty).</summary>
    public List<PlayerRegistrationResponse>? Registrations { get; set; }

    /// <summary>Active suspensions with their scope and matches left; only with includeDiscipline (null when none).</summary>
    public List<PlayerSuspensionResponse>? Suspensions { get; set; }

    /// <summary>Accumulated yellow/red cards and proximity to a ban per scope; only with includeDiscipline (null when none).</summary>
    public List<PlayerCardStatusResponse>? Discipline { get; set; }

    /// <summary>Can he play the club's next match, and why not; see <see cref="NextMatchResponse"/>.</summary>
    public NextMatchResponse? NextMatch { get; set; }

    /// <summary>Only for a player on trial at the club: the day his trial ends.</summary>
    public string? TrialUntil { get; set; }

    /// <summary>
    /// His contract and transfer situation; only with includeContracts. A field is left out when the game didn't send it
    /// (see the squad's warnings).
    /// </summary>
    public PlayerContractResponse? Contract { get; set; }

    /// <summary>Only with includeContracts: the playing time his contract agrees and the one he is getting.</summary>
    public SquadStatusResponse? SquadStatus { get; set; }

    /// <summary>Only with includeContracts, for a player the club has on loan out: the loan's terms (wage, fees, clauses, options).</summary>
    public PlayerLoanResponse? Loan { get; set; }

    /// <summary>Only for a player the club has on loan out: the club he is on loan at.</summary>
    public string? LoanClub { get; set; }

    /// <summary>Only for a player the club has on loan out: the day the loan ends (yyyy-MM-dd).</summary>
    public string? LoanEndDate { get; set; }

    /// <summary>Category ("technical", "mental", ...) to attribute name to value: "12", "11-14" or null if masked.</summary>
    public Dictionary<string, Dictionary<string, RatingResponse?>>? Attributes { get; set; }

    /// <summary>This season, all competitive matches for the club together.</summary>
    public PlayerSeasonStatsResponse? SeasonStats { get; set; }

    /// <summary>
    /// The stat groups asked for (statGroups): "usage" (appearances, starts, bench, player-of-the-match awards, average rating, height, minutes, whether the game tracked him in detail,
    /// kilometres run per 90), then each group as stat to number. Per-90 figures are the season's, all competitive
    /// matches for the club together; percentages run 0-100. A zero is a real zero; a group missing is one the game
    /// didn't track for him (or he's not a goalkeeper), and under 90 minutes there's only "usage".
    /// </summary>
    public Dictionary<string, object>? StatGroups { get; set; }

    public int? CurrentAbility { get; set; }
    public int? PotentialAbility { get; set; }
}
