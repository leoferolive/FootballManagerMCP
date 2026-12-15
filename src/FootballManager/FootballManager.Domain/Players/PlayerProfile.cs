using FootballManager.Domain.Scouting;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Transfers;

namespace FootballManager.Domain.Players;

/// <summary>
/// A single player as the user's club sees him, whoever he plays for: what the scouts know of him (a
/// <see cref="ScoutedPlayer"/>, so ranges where knowledge is partial and masked values left out: FM's fog of war) with
/// his public bio, career totals, injury, loan, season numbers and contract summary, which the game shows for any player.
/// A player of the user's own club also comes with the contract's private side: squad role, bonuses and clauses.
/// </summary>
public class PlayerProfile : ScoutedPlayer
{
    /// <summary>yyyy-MM-dd.</summary>
    public string? DateOfBirth { get; set; }

    /// <summary>Height in centimetres.</summary>
    public int? HeightCm { get; set; }

    public int? ClubId { get; set; }

    /// <summary>He belongs to the user's first-team squad (trialists included).</summary>
    public bool IsOwnClub { get; set; }

    /// <summary>Every nationality he holds, as the game lists them.</summary>
    public string? Nationalities { get; set; }

    /// <summary>The nations he counts as home-grown for, as the game words it.</summary>
    public string? HomeGrown { get; set; }

    /// <summary>His natural position code in the game's display language.</summary>
    public string? NaturalPosition { get; set; }

    /// <summary>Every position he can play as FM's English codes, whatever language the game runs in.</summary>
    public List<PitchPosition>? PositionCodes { get; set; }

    public string? Personality { get; set; }
    public string? MediaDescription { get; set; }
    public string? MediaHandling { get; set; }

    /// <summary>Known player traits (preferred moves); empty when none or masked by scouting.</summary>
    public List<PlayerTrait> Traits { get; set; } = [];

    public int? InternationalCaps { get; set; }
    public int? InternationalGoals { get; set; }
    public int? CareerAppearances { get; set; }
    public int? CareerGoals { get; set; }
    public int? CareerLeagueAppearances { get; set; }
    public int? CareerLeagueGoals { get; set; }

    public bool IsInjured { get; set; }

    /// <summary>Average match rating this season; null without appearances.</summary>
    public double? AverageRating { get; set; }

    public PlayerInjury? Injury { get; set; }

    /// <summary>His loan situation as the game words it (listed for loan, ...); null when none.</summary>
    public string? LoanStatus { get; set; }

    /// <summary>Set while he is on loan.</summary>
    public PlayerLoanSummary? Loan { get; set; }

    public int? InterestedClubsCount { get; set; }
    public int? ActiveTransferOffersCount { get; set; }

    /// <summary>For a player on trial at the club: yyyy-MM-dd when his trial ends.</summary>
    public string? TrialUntil { get; set; }

    /// <summary>This season's competitive numbers; null when not asked for or without appearances.</summary>
    public PlayerSeasonStats? SeasonStats { get; set; }

    /// <summary>The squad role agreed in the contract (own club only), in the game's words.</summary>
    public string? SquadStatus { get; set; }

    /// <summary>The staff's advice on renewing (own club only).</summary>
    public string? RenewalAdvice { get; set; }

    /// <summary>The contract's bonuses (own club only); null when the game didn't send them.</summary>
    public List<ContractAddOn>? Bonuses { get; set; }

    /// <summary>The contract's clauses, release clauses among them (own club only); null when the game didn't send them.</summary>
    public List<ContractAddOn>? Clauses { get; set; }

    /// <summary>Hidden data was asked for but the game masks it (no In-Game Editor).</summary>
    public bool HiddenDataMasked { get; set; }

    /// <summary>What the game left unanswered while reading him, so a missing value may be unknown rather than none.</summary>
    public List<string> Warnings { get; set; } = [];
}
