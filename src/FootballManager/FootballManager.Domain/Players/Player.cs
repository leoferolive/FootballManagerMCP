using FootballManager.Domain.Tactics;

namespace FootballManager.Domain.Players;

/// <summary>
/// A player as the user's club sees them. Text values (positions, role, morale, personality) are in the game's
/// display language.
/// </summary>
public class Player
{
    /// <summary>FM's unique id for the person, stable for the lifetime of the save.</summary>
    public int Id { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }

    /// <summary>Positions as FM abbreviates them, e.g. "D (C)" or "M/MO (G)".</summary>
    public string? Positions { get; set; }

    /// <summary>Every position he can play as FM's English codes, whatever language the game runs in. Null when the mask wasn't read.</summary>
    public List<PitchPosition>? PositionCodes { get; set; }

    /// <summary>The foot he favours and how well he uses each. Null when it wasn't read or the game doesn't tell.</summary>
    public PlayerFoot? Foot { get; set; }

    public string? BestRole { get; set; }
    public string? Personality { get; set; }
    public string? Morale { get; set; }

    /// <summary>Physical condition in percent; null while the player is injured.</summary>
    public int? Condition { get; set; }

    /// <summary>Match sharpness in percent.</summary>
    public int? MatchSharpness { get; set; }
    public bool IsInjured { get; set; }

    /// <summary>Average match rating this season; null without appearances.</summary>
    public double? AverageRating { get; set; }

    /// <summary>The statuses the game shows for them: injured, transfer listed, needs a rest, a promise due, ...</summary>
    public List<PlayerStatus> Statuses { get; set; } = [];

    /// <summary>True for a player the club has on loan in (a loan contract is valid and he plays for the club). Not read for other teams' squads.</summary>
    public bool IsOnLoanIn { get; set; }

    /// <summary>The other squads of the club (their keys: first, reserves, youth, ...) this player is also in; null unless a squad other than the first team was asked for, and when he is in no other.</summary>
    public List<string>? AlsoInSquads { get; set; }

    /// <summary>Squad registration status per competition; only filled with includeRegistration.</summary>
    public List<PlayerRegistration> Registrations { get; set; } = [];

    /// <summary>Active suspensions across competitions; only filled with includeDiscipline.</summary>
    public List<PlayerSuspension> Suspensions { get; set; } = [];

    /// <summary>Accumulated cards and proximity to a ban per competition scope; only filled with includeDiscipline.</summary>
    public List<PlayerCardStatus> Discipline { get; set; } = [];

    /// <summary>True when the read did not ask the game for the statuses (another team's squad): an empty Statuses then means unknown, not none.</summary>
    public bool StatusesUnread { get; set; }

    /// <summary>For a player on trial at the club: the day his trial ends (yyyy-MM-dd). Null for the club's own players.</summary>
    public string? TrialUntil { get; set; }

    /// <summary>His contract and transfer situation. Only filled when asked for (includeContracts).</summary>
    public PlayerContract? Contract { get; set; }

    /// <summary>His squad status (the playing time agreed and the one he is getting). Only filled with includeContracts.</summary>
    public SquadStatus? SquadStatus { get; set; }

    /// <summary>For a player on loan out: the loan's terms (wage, fees, clauses, options). Only filled with includeContracts, in the loanedOut list.</summary>
    public PlayerLoan? Loan { get; set; }

    /// <summary>True when the game hadn't sent (or rejected) some of the contract's values: a missing one is unknown, not zero.</summary>
    public bool ContractIncomplete { get; set; }

    /// <summary>True when the wage the club pays (not the whole contract's) is pending or was rejected: then "no wage" can't be read as N/D.</summary>
    public bool ClubWageUnanswered { get; set; }

    /// <summary>For a player on loan out: the club he is on loan at. Null when not read.</summary>
    public string? LoanClub { get; set; }

    /// <summary>For a player on loan out: the day the loan ends (yyyy-MM-dd). Null when not read.</summary>
    public string? LoanEndDate { get; set; }

    public List<PlayerAttribute> Attributes { get; set; } = [];

    /// <summary>Only filled when asked for.</summary>
    public PlayerSeasonStats? SeasonStats { get; set; }

    /// <summary>The season's numbers in the stat groups asked for, with the minutes behind them. Null when asked for none.</summary>
    public PlayerSeasonDetail? StatGroups { get; set; }

    /// <summary>Hidden. Only requested when the user agreed to see hidden data; null when the game masks it.</summary>
    public int? CurrentAbility { get; set; }

    /// <summary>Hidden. Only requested when the user agreed to see hidden data; null when the game masks it.</summary>
    public int? PotentialAbility { get; set; }

    public bool HasHiddenValues => CurrentAbility is not null
        || PotentialAbility is not null
        || Attributes.Any(a => a.Category == AttributeCategory.Hidden && a.IsKnown);
}
