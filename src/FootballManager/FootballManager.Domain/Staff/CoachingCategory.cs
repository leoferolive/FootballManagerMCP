using FootballManager.Domain.Tactics;

namespace FootballManager.Domain.Staff;

/// <summary>Coach workload in a training category as FM reports it (1 to 4).</summary>
public enum CoachingWorkload
{
    None,
    Light,
    Average,
    Heavy,
    VeryHeavy
}

/// <summary>A training coaching category with its lead coach's star rating (0-20, 20 = five stars), workload and assigned coaches.</summary>
public class CoachingCategory
{
    /// <summary>Our key for the category: AttackingTactical, AttackingTechnical, DefendingTactical, DefendingTechnical, PossessionTactical, PossessionTechnical, Goalkeeping, Fitness, SetPieces.</summary>
    public required string Category { get; set; }

    /// <summary>The main coach's rating in the category (a range while the user's knowledge of him is incomplete).</summary>
    public Rating? Rating { get; set; }

    /// <summary>Null when the game didn't answer it (never read as None).</summary>
    public CoachingWorkload? Workload { get; set; }
    public List<CategoryCoach> Coaches { get; set; } = [];
}

/// <summary>One coach assigned to a training coaching category with his rating in it.</summary>
public class CategoryCoach
{
    public int StaffId { get; set; }
    public string Name { get; set; } = string.Empty;
    public Rating? Rating { get; set; }
}

/// <summary>A coach's star rating (0-20) in one assigned training category.</summary>
public class StaffCategoryRating
{
    public required string Category { get; set; }
    public Rating? Rating { get; set; }
}
