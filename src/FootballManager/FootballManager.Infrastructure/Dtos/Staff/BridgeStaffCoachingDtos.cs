using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Tactics;

namespace FootballManager.Infrastructure.Dtos.Staff;

/// <summary>A person's coaching qualification and course.</summary>
internal sealed class BridgeCoachingBadgesDto
{
    public string? CoachingQualificationBadgeString { get; set; }
}

/// <summary>A person's job as a record: its type is the game's number for the job.</summary>
internal sealed class BridgeStaffJobDto
{
    public int? JobType { get; set; }
    public string? JobString { get; set; }
}

/// <summary>One job of a department's board quota.</summary>
internal sealed class BridgeStaffSubGroupJobDto
{
    public int? JobType { get; set; }
    public string? JobString { get; set; }
    public int? Count { get; set; }
    public int? MaxValue { get; set; }
}

/// <summary>The three departments of the staff, read on the team.</summary>
internal sealed class BridgeStaffSubGroupsDto
{
    [JsonPropertyName(StaffConstants.CoachingCount)]
    public int? CoachingCount { get; set; }

    [JsonPropertyName(StaffConstants.CoachingMax)]
    public int? CoachingMax { get; set; }

    [JsonPropertyName(StaffConstants.CoachingVacancies)]
    public string? CoachingVacancies { get; set; }

    [JsonPropertyName(StaffConstants.CoachingFeedback)]
    public string? CoachingFeedback { get; set; }

    [JsonPropertyName(StaffConstants.CoachingJobs)]
    public List<BridgeStaffSubGroupJobDto>? CoachingJobs { get; set; }

    [JsonPropertyName(StaffConstants.RecruitmentCount)]
    public int? RecruitmentCount { get; set; }

    [JsonPropertyName(StaffConstants.RecruitmentMax)]
    public int? RecruitmentMax { get; set; }

    [JsonPropertyName(StaffConstants.RecruitmentVacancies)]
    public string? RecruitmentVacancies { get; set; }

    [JsonPropertyName(StaffConstants.RecruitmentFeedback)]
    public string? RecruitmentFeedback { get; set; }

    [JsonPropertyName(StaffConstants.RecruitmentJobs)]
    public List<BridgeStaffSubGroupJobDto>? RecruitmentJobs { get; set; }

    [JsonPropertyName(StaffConstants.MedicalCount)]
    public int? MedicalCount { get; set; }

    [JsonPropertyName(StaffConstants.MedicalMax)]
    public int? MedicalMax { get; set; }

    [JsonPropertyName(StaffConstants.MedicalVacancies)]
    public string? MedicalVacancies { get; set; }

    [JsonPropertyName(StaffConstants.MedicalFeedback)]
    public string? MedicalFeedback { get; set; }

    [JsonPropertyName(StaffConstants.MedicalJobs)]
    public List<BridgeStaffSubGroupJobDto>? MedicalJobs { get; set; }
}

/// <summary>The lead coach's rating in each training category (a range while the user's knowledge is incomplete).</summary>
internal sealed class BridgeCategoryRatingsDto
{
    public BridgeRatingDto? AttackingTacticalCategory { get; set; }
    public BridgeRatingDto? AttackingTechnicalCategory { get; set; }
    public BridgeRatingDto? DefendingTacticalCategory { get; set; }
    public BridgeRatingDto? DefendingTechnicalCategory { get; set; }
    public BridgeRatingDto? PossessionTacticalCategory { get; set; }
    public BridgeRatingDto? PossessionTechnicalCategory { get; set; }
    public BridgeRatingDto? GoalkeepingCategory { get; set; }
    public BridgeRatingDto? FitnessCategory { get; set; }
    public BridgeRatingDto? SetPiecesCategory { get; set; }
}

/// <summary>The workload of each training category as the game numbers it (1 light to 4 very heavy).</summary>
internal sealed class BridgeCategoryWorkloadsDto
{
    public int? AttackingTacticalCategory { get; set; }
    public int? AttackingTechnicalCategory { get; set; }
    public int? DefendingTacticalCategory { get; set; }
    public int? DefendingTechnicalCategory { get; set; }
    public int? PossessionTacticalCategory { get; set; }
    public int? PossessionTechnicalCategory { get; set; }
    public int? GoalkeepingCategory { get; set; }
    public int? FitnessCategory { get; set; }
    public int? SetPiecesCategory { get; set; }
}

internal sealed class BridgeCoachAssignmentsDto
{
    public BridgeCategoryRatingsDto? LeadCoachRating { get; set; }
    public BridgeCategoryWorkloadsDto? CoachWorkload { get; set; }
}

internal sealed class BridgeCoachAssignmentsRecordDto
{
    [JsonPropertyName(StaffConstants.CoachAssignments)]
    public BridgeCoachAssignmentsDto? CoachAssignments { get; set; }
}

/// <summary>Whether a coach covers a category and how good he is in it.</summary>
internal sealed class BridgeCoachCategorySlotDto
{
    public bool? IsAssigned { get; set; }
    public BridgeRatingDto? StarRange { get; set; }
}

/// <summary>A row of the coach assignment screen: a coach and what he covers in each category.</summary>
internal sealed class BridgeCoachAssignmentRowDto
{
    [JsonPropertyName(StaffConstants.AssignmentCoachId)]
    public int? CoachId { get; set; }

    [JsonPropertyName(StaffConstants.AssignmentCoachName)]
    public string? CoachName { get; set; }

    [JsonPropertyName(StaffConstants.AttackingTactical)]
    public BridgeCoachCategorySlotDto? AttackingTacticalCategory { get; set; }

    [JsonPropertyName(StaffConstants.AttackingTechnical)]
    public BridgeCoachCategorySlotDto? AttackingTechnicalCategory { get; set; }

    [JsonPropertyName(StaffConstants.DefendingTactical)]
    public BridgeCoachCategorySlotDto? DefendingTacticalCategory { get; set; }

    [JsonPropertyName(StaffConstants.DefendingTechnical)]
    public BridgeCoachCategorySlotDto? DefendingTechnicalCategory { get; set; }

    [JsonPropertyName(StaffConstants.PossessionTactical)]
    public BridgeCoachCategorySlotDto? PossessionTacticalCategory { get; set; }

    [JsonPropertyName(StaffConstants.PossessionTechnical)]
    public BridgeCoachCategorySlotDto? PossessionTechnicalCategory { get; set; }

    [JsonPropertyName(StaffConstants.GoalkeepingCategory)]
    public BridgeCoachCategorySlotDto? GoalkeepingCategory { get; set; }

    [JsonPropertyName(StaffConstants.FitnessCategory)]
    public BridgeCoachCategorySlotDto? FitnessCategory { get; set; }

    [JsonPropertyName(StaffConstants.SetPiecesCategory)]
    public BridgeCoachCategorySlotDto? SetPiecesCategory { get; set; }
}
