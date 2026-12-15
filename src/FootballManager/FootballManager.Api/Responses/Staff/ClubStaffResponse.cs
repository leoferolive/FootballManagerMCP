using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Staff;

/// <summary>The user's club's staff. Values the game didn't answer are left out.</summary>
public class ClubStaffResponse
{
    /// <summary>How many people the game lists (staff and board).</summary>
    public int Count { get; set; }

    public List<StaffMemberResponse> Members { get; set; } = [];

    /// <summary>Headcount, board limit and vacancies per department; only with includeCoaching.</summary>
    public List<StaffDepartmentSummaryResponse>? Departments { get; set; }

    /// <summary>The training coaching categories with the main coach's rating, workload and coaches; only with includeCoaching.</summary>
    public List<CoachingCategoryResponse>? CoachingCategories { get; set; }

    /// <summary>Who handles what: tabs only with includeResponsibilities (available false otherwise).</summary>
    public StaffResponsibilitiesResponse Responsibilities { get; set; } = new();

    /// <summary>What is missing or uncertain, to pass on to the user.</summary>
    public List<string>? Warnings { get; set; }
}

public class StaffMemberResponse
{
    /// <summary>The game's id of the person.</summary>
    public int? Id { get; set; }

    public string? Name { get; set; }

    /// <summary>The job in the game's language: not a stable key, don't match it across languages.</summary>
    public string? Job { get; set; }

    /// <summary>The contract's last day (yyyy-MM-dd); left out for people without a contract (board).</summary>
    public string? ContractEnd { get; set; }

    /// <summary>The contract's first day (yyyy-MM-dd).</summary>
    public string? ContractStart { get; set; }

    /// <summary>The contract's kind or term, in the game's language.</summary>
    public string? ContractType { get; set; }

    /// <summary>What the club pays him: display the game's text in the user's currency and period (quote it), amount the raw number per week (see the other money fields' rawUnit).</summary>
    public MoneyResponse? Wage { get; set; }

    public int? Age { get; set; }

    /// <summary>In the game's language.</summary>
    public string? Nationality { get; set; }

    /// <summary>The team the job is for (first team, under-20, ...), the game's text, not a key.</summary>
    public string? Team { get; set; }

    /// <summary>Coaching, Recruitment or Medical, named by the job's type number through the board's quotas; left out for jobs in none (board). It covers the youth teams' staff too (see team), so it can name more people than the board's count.</summary>
    public string? Department { get; set; }

    /// <summary>The coaching licence, in the game's language.</summary>
    public string? CoachingLicence { get; set; }

    public string? CoachingStyle { get; set; }

    /// <summary>The training category he is best in, in the game's language.</summary>
    public string? BestCoachingCategory { get; set; }

    /// <summary>The categories he covers in training with his rating (0-20); only with includeCoaching, left out when none.</summary>
    public List<StaffCategoryRatingResponse>? CoachingAssignments { get; set; }

    /// <summary>Attributes 1 to 20; each one the game shows as "-" is left out. Left out entirely for board members.</summary>
    public StaffAttributesResponse? Attributes { get; set; }
}

public class StaffAttributesResponse
{
    public int? Attacking { get; set; }
    public int? Defending { get; set; }
    public int? Fitness { get; set; }
    public int? Tactical { get; set; }
    public int? Technical { get; set; }
    public int? GoalkeepingCoaching { get; set; }
    public int? WorkingWithYoungsters { get; set; }
    public int? Determination { get; set; }
    public int? Motivating { get; set; }
    public int? Adaptability { get; set; }
    public int? TacticalKnowledge { get; set; }
    public int? Negotiating { get; set; }
    public int? Physiotherapy { get; set; }
    public int? SportsScience { get; set; }
    public int? JudgingPlayerAbility { get; set; }
    public int? JudgingPlayerPotential { get; set; }
    public int? JudgingStaffAbility { get; set; }
    public int? SetPieces { get; set; }
    public int? PeopleManagement { get; set; }
    public int? AnalysingData { get; set; }
}

/// <summary>Headcount (the first team's staff), board limit and vacancies of one department; vacancies and boardFeedback are the game's text.</summary>
public class StaffDepartmentSummaryResponse
{
    public required string Department { get; set; }
    public int? Count { get; set; }
    public int? MaxAllowed { get; set; }
    public string? Vacancies { get; set; }
    public string? BoardFeedback { get; set; }
}

/// <summary>A training coaching category: the main coach's rating (0-20, the game's stars where 20 = five), the workload and the coaches.</summary>
public class CoachingCategoryResponse
{
    /// <summary>AttackingTactical, AttackingTechnical, DefendingTactical, DefendingTechnical, PossessionTactical, PossessionTechnical, Goalkeeping, Fitness or SetPieces.</summary>
    public required string Category { get; set; }

    public RatingResponse? Rating { get; set; }

    /// <summary>None, Light, Average, Heavy or VeryHeavy; left out when the game didn't answer it.</summary>
    public string? Workload { get; set; }

    /// <summary>The coaches assigned, best first; left out when none.</summary>
    public List<CategoryCoachResponse>? Coaches { get; set; }
}

public class CategoryCoachResponse
{
    public int StaffId { get; set; }
    public string Name { get; set; } = string.Empty;
    public RatingResponse? Rating { get; set; }
}

public class StaffCategoryRatingResponse
{
    public required string Category { get; set; }
    public RatingResponse? Rating { get; set; }
}

public class StaffResponsibilitiesResponse
{
    /// <summary>True when the matrix was read; false when it wasn't asked for or the game didn't answer (see warnings).</summary>
    public bool Available { get; set; }

    /// <summary>The screen's tabs (ids 0-8); left out unless available.</summary>
    public List<ResponsibilityTabResponse>? Tabs { get; set; }
}

public class ResponsibilityTabResponse
{
    /// <summary>Stable within a game version; the name is the game's text in its language, not a key.</summary>
    public int? Id { get; set; }

    public string? Name { get; set; }

    public List<ResponsibilityGroupResponse> Groups { get; set; } = [];
}

public class ResponsibilityGroupResponse
{
    public int? Id { get; set; }

    public string? Name { get; set; }

    /// <summary>The team the group is about; the same group repeats per team.</summary>
    public int? TeamId { get; set; }

    public string? TeamName { get; set; }

    public bool FirstTeam { get; set; }

    /// <summary>Whether the game recommends staff (not the user) to be in control.</summary>
    public bool? RecommendedStaffInControl { get; set; }

    public List<ResponsibilityResponse> Items { get; set; } = [];
}

public class ResponsibilityResponse
{
    /// <summary>The game's text in its language.</summary>
    public string? Name { get; set; }

    public bool? UserInControl { get; set; }

    /// <summary>Whether the user may reassign it.</summary>
    public bool? CanChange { get; set; }

    /// <summary>Who handles it (the user's manager when the user does); left out when the game names nobody.</summary>
    public ResponsibilityOwnerResponse? InCharge { get; set; }
}

public class ResponsibilityOwnerResponse
{
    public int? Id { get; set; }

    public string? Name { get; set; }

    /// <summary>The job in the game's language: not a stable key.</summary>
    public string? Job { get; set; }
}
