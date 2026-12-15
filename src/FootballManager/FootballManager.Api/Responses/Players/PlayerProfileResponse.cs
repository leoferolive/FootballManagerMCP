using FootballManager.Api.Responses.Scouting;
using FootballManager.Api.Responses.Transfers;

namespace FootballManager.Api.Responses.Players;

/// <summary>
/// A single player's profile, respecting FM's fog of war: what the scouts know of him (the fields of get_scouted_players:
/// stars, grade, knowledge, value and wage ranges, best role, attributes as ranges, report, statuses) plus his public bio,
/// career totals, injury, loan, season numbers and contract summary. Masked values are left out.
/// </summary>
public class PlayerProfileResponse : ScoutedPlayerResponse
{
    /// <summary>yyyy-MM-dd.</summary>
    public string? DateOfBirth { get; set; }

    public int? HeightCm { get; set; }
    public int? ClubId { get; set; }

    /// <summary>Only sent when the player belongs to the user's first-team squad (trialists included).</summary>
    public bool? IsOwnClub { get; set; }

    public string? Nationalities { get; set; }
    public string? HomeGrown { get; set; }
    public string? NaturalPosition { get; set; }

    /// <summary>Every position he can play, as FM's English codes.</summary>
    public List<string>? PositionCodes { get; set; }

    public string? Personality { get; set; }
    public string? MediaDescription { get; set; }
    public string? MediaHandling { get; set; }

    /// <summary>Known traits (preferred moves); left out when none or masked by scouting.</summary>
    public List<PlayerTraitResponse>? Traits { get; set; }

    public int? InternationalCaps { get; set; }
    public int? InternationalGoals { get; set; }
    public int? CareerAppearances { get; set; }
    public int? CareerGoals { get; set; }
    public int? CareerLeagueAppearances { get; set; }
    public int? CareerLeagueGoals { get; set; }

    /// <summary>Only sent when true.</summary>
    public bool? IsInjured { get; set; }

    public double? AverageRating { get; set; }
    public PlayerInjuryResponse? Injury { get; set; }
    public string? LoanStatus { get; set; }

    /// <summary>Set while he is on loan.</summary>
    public PlayerLoanSummaryResponse? Loan { get; set; }

    public int? InterestedClubsCount { get; set; }
    public int? ActiveTransferOffersCount { get; set; }

    /// <summary>For a player on trial at the club: when his trial ends.</summary>
    public string? TrialUntil { get; set; }

    /// <summary>This season's competitive numbers (only with includeStats).</summary>
    public PlayerSeasonStatsResponse? SeasonStats { get; set; }

    /// <summary>His contract summary: end date, kind, wage {amount, display} (what the user's club would pay) and fullWage, value estimate, asking price, transfer status.</summary>
    public PlayerContractResponse? Contract { get; set; }

    /// <summary>Own club only: the squad role agreed in the contract, the staff's advice on renewing, its bonuses and clauses.</summary>
    public string? SquadStatus { get; set; }
    public string? RenewalAdvice { get; set; }
    public List<ContractAddOnResponse>? Bonuses { get; set; }
    public List<ContractAddOnResponse>? Clauses { get; set; }

    /// <summary>Only sent when true: hidden data was requested without the In-Game Editor, so it comes back null.</summary>
    public bool? HiddenDataMasked { get; set; }

    /// <summary>What the game left unanswered while reading him; only sent when there is something.</summary>
    public List<string>? Warnings { get; set; }
}
