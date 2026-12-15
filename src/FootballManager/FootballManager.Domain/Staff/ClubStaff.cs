using FootballManager.Domain.Common;

namespace FootballManager.Domain.Staff;

/// <summary>
/// The user's club's staff (backroom and board) as the game's staff list holds them. Reads only.
/// </summary>
public class ClubStaff
{
    public List<StaffMember> Members { get; set; } = [];

    public StaffResponsibilities Responsibilities { get; set; } = new();

    /// <summary>Headcount, board limit and vacancies per department; only with includeCoaching.</summary>
    /// <summary>True when the board's quotas were read, so each person's department could be named (the answer's department is only trustworthy then).</summary>
    public bool DepartmentsRead { get; set; }

    public List<StaffDepartmentSummary> Departments { get; set; } = [];

    /// <summary>The training coaching categories with the main coach's rating, workload and coaches; only with includeCoaching.</summary>
    public List<CoachingCategory> CoachingCategories { get; set; } = [];

    /// <summary>What to tell the user about what is missing or uncertain.</summary>
    public List<string> Warnings { get; set; } = [];
}

public class StaffMember
{
    /// <summary>The game's unique id of the person.</summary>
    public int? Id { get; set; }

    public string? Name { get; set; }

    /// <summary>The job as the game words it, in the game's language (e.g. "Treinador de Guarda-redes"). Not a stable key: don't match it across languages.</summary>
    public string? Job { get; set; }

    /// <summary>The contract's last day (yyyy-MM-dd), or null when the person has none (e.g. board members) or the game didn't say.</summary>
    public string? ContractEnd { get; set; }

    public int? Age { get; set; }

    /// <summary>In the game's language.</summary>
    public string? Nationality { get; set; }

    /// <summary>The team the job is for (first team, under-20, ...), as the game words it: its text, not a key.</summary>
    public string? Team { get; set; }

    /// <summary>The game's number for the job, which names the department through the board's quotas (not for the answer).</summary>
    public int? JobType { get; set; }

    /// <summary>The board's department the job belongs to (read with the board's quotas, by the job's type number, not its text); null when not read or unknown.</summary>
    public StaffDepartment? Department { get; set; }

    /// <summary>The coaching licence, as the game words it.</summary>
    public string? CoachingLicence { get; set; }

    public string? CoachingStyle { get; set; }

    /// <summary>The training category he is best in, as the game words it.</summary>
    public string? BestCoachingCategory { get; set; }

    /// <summary>What the club pays him: the raw number per week and the game's text (see <see cref="MoneyValue.RawUnit"/>); null when the game doesn't say.</summary>
    public MoneyValue? Wage { get; set; }

    /// <summary>The contract's first day (yyyy-MM-dd).</summary>
    public string? ContractStart { get; set; }

    /// <summary>The contract's kind or term, as the game words it.</summary>
    public string? ContractType { get; set; }

    /// <summary>The categories he covers in training, with his rating in each; only with includeCoaching.</summary>
    public List<StaffCategoryRating> CoachingAssignments { get; set; } = [];

    /// <summary>Null when the game gives the person no staff attributes (board members).</summary>
    public StaffAttributes? Attributes { get; set; }
}

/// <summary>
/// The game's staff attributes, 1 to 20. A value the game shows as "-" (not applicable to the person's job, or
/// not known to the user) or outside 1 to 20 is null, never a zero.
/// </summary>
public class StaffAttributes
{
    // Coaching.
    public int? Attacking { get; set; }
    public int? Defending { get; set; }
    public int? Fitness { get; set; }
    public int? Tactical { get; set; }
    public int? Technical { get; set; }
    public int? GoalkeepingCoaching { get; set; }
    public int? WorkingWithYoungsters { get; set; }

    // Mental.
    public int? Determination { get; set; }
    public int? Motivating { get; set; }
    public int? Adaptability { get; set; }
    public int? TacticalKnowledge { get; set; }
    public int? Negotiating { get; set; }

    // Medical and sports science.
    public int? Physiotherapy { get; set; }
    public int? SportsScience { get; set; }

    // Scouting and judging.
    public int? JudgingPlayerAbility { get; set; }
    public int? JudgingPlayerPotential { get; set; }
    public int? JudgingStaffAbility { get; set; }

    public int? SetPieces { get; set; }
    public int? PeopleManagement { get; set; }
    public int? AnalysingData { get; set; }

    public bool HasAny => Attacking is not null || Defending is not null || Fitness is not null || Tactical is not null
        || Technical is not null || GoalkeepingCoaching is not null || WorkingWithYoungsters is not null
        || Determination is not null || Motivating is not null || Adaptability is not null || TacticalKnowledge is not null
        || Negotiating is not null || Physiotherapy is not null || SportsScience is not null
        || JudgingPlayerAbility is not null || JudgingPlayerPotential is not null || JudgingStaffAbility is not null
        || SetPieces is not null || PeopleManagement is not null || AnalysingData is not null;
}

/// <summary>
/// Who handles which responsibility, as the game's responsibilities screen lists it (read from the screen's edit
/// session, never changed). <see cref="Available"/> is false when it wasn't asked for or the game didn't answer.
/// </summary>
public class StaffResponsibilities
{
    public bool Available { get; set; }

    public List<ResponsibilityTab> Tabs { get; set; } = [];
}

/// <summary>One tab of the screen (ids 0-8 in FM27 27.2.0: board, staff, scouting, transfers, media, training, tactics, match day, set pieces).</summary>
public class ResponsibilityTab
{
    /// <summary>The tab's id: stable within a game version. The name is the game's text in its language, not a key.</summary>
    public int? Id { get; set; }

    public string? Name { get; set; }

    public List<ResponsibilityGroup> Groups { get; set; } = [];
}

/// <summary>A group of responsibilities; the same group repeats per team (first team, under-20, under-17).</summary>
public class ResponsibilityGroup
{
    public int? Id { get; set; }

    public string? Name { get; set; }

    public int? TeamId { get; set; }

    public string? TeamName { get; set; }

    public bool FirstTeam { get; set; }

    /// <summary>Whether the game recommends a staff member (not the user) to be in control of this group.</summary>
    public bool? RecommendedStaffInControl { get; set; }

    public List<Responsibility> Items { get; set; } = [];
}

public class Responsibility
{
    /// <summary>The game's text in its language (names the club or team it applies to).</summary>
    public string? Name { get; set; }

    public bool? UserInControl { get; set; }

    /// <summary>Whether the user may reassign it.</summary>
    public bool? CanChange { get; set; }

    /// <summary>Who handles it: null when the game names nobody.</summary>
    public ResponsibilityOwner? InCharge { get; set; }
}

/// <summary>The person in charge of a responsibility: the user's manager when the user handles it.</summary>
public class ResponsibilityOwner
{
    public int? Id { get; set; }

    public string? Name { get; set; }

    /// <summary>The job in the game's language: not a stable key.</summary>
    public string? Job { get; set; }
}
