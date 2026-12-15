using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Scouting;

namespace FootballManager.Infrastructure.Dtos.Staff;

/// <summary>One staff attribute as the game's attribute record gives it; "-" as the text means not applicable or unknown.</summary>
internal sealed class BridgeStaffAttributeDto
{
    public int? PropertyValue { get; set; }
    public string? DisplayString { get; set; }
}

/// <summary>One person of the club's staff list, keyed by the game's property paths.</summary>
internal sealed class BridgeStaffMemberDto
{
    [JsonPropertyName(GameConstants.UniqueId)]
    public int? Id { get; set; }

    [JsonPropertyName(GameConstants.Name)]
    public string? Name { get; set; }

    [JsonPropertyName(StaffConstants.Job)]
    public string? Job { get; set; }

    [JsonPropertyName(ContractConstants.EndDate)]
    public string? ContractEnd { get; set; }

    [JsonPropertyName(ContractConstants.HasEndDate)]
    public bool? HasContractEnd { get; set; }

    [JsonPropertyName(StaffConstants.Attacking)]
    public BridgeStaffAttributeDto? Attacking { get; set; }

    [JsonPropertyName(StaffConstants.Defending)]
    public BridgeStaffAttributeDto? Defending { get; set; }

    [JsonPropertyName(StaffConstants.Fitness)]
    public BridgeStaffAttributeDto? Fitness { get; set; }

    [JsonPropertyName(StaffConstants.Tactical)]
    public BridgeStaffAttributeDto? Tactical { get; set; }

    [JsonPropertyName(StaffConstants.Technical)]
    public BridgeStaffAttributeDto? Technical { get; set; }

    [JsonPropertyName(StaffConstants.GoalkeepingCoaching)]
    public BridgeStaffAttributeDto? GoalkeepingCoaching { get; set; }

    [JsonPropertyName(StaffConstants.WorkingWithYoungsters)]
    public BridgeStaffAttributeDto? WorkingWithYoungsters { get; set; }

    [JsonPropertyName(StaffConstants.Determination)]
    public BridgeStaffAttributeDto? Determination { get; set; }

    [JsonPropertyName(StaffConstants.Motivating)]
    public BridgeStaffAttributeDto? Motivating { get; set; }

    [JsonPropertyName(StaffConstants.Adaptability)]
    public BridgeStaffAttributeDto? Adaptability { get; set; }

    [JsonPropertyName(StaffConstants.TacticalKnowledge)]
    public BridgeStaffAttributeDto? TacticalKnowledge { get; set; }

    [JsonPropertyName(StaffConstants.Negotiating)]
    public BridgeStaffAttributeDto? Negotiating { get; set; }

    [JsonPropertyName(StaffConstants.Physiotherapy)]
    public BridgeStaffAttributeDto? Physiotherapy { get; set; }

    [JsonPropertyName(StaffConstants.SportsScience)]
    public BridgeStaffAttributeDto? SportsScience { get; set; }

    [JsonPropertyName(StaffConstants.JudgingPlayerAbility)]
    public BridgeStaffAttributeDto? JudgingPlayerAbility { get; set; }

    [JsonPropertyName(StaffConstants.JudgingPlayerPotential)]
    public BridgeStaffAttributeDto? JudgingPlayerPotential { get; set; }

    [JsonPropertyName(StaffConstants.JudgingStaffAbility)]
    public BridgeStaffAttributeDto? JudgingStaffAbility { get; set; }

    [JsonPropertyName(StaffConstants.SetPieces)]
    public BridgeStaffAttributeDto? SetPieces { get; set; }

    [JsonPropertyName(StaffConstants.PeopleManagement)]
    public BridgeStaffAttributeDto? PeopleManagement { get; set; }

    [JsonPropertyName(StaffConstants.AnalysingData)]
    public BridgeStaffAttributeDto? AnalysingData { get; set; }

    [JsonPropertyName(GameConstants.Age)]
    public int? Age { get; set; }

    [JsonPropertyName(StaffConstants.Nationality)]
    public string? Nationality { get; set; }

    /// <summary>The job as a record: its JobType names the department through the board's quotas.</summary>
    [JsonPropertyName(StaffConstants.ContextJob)]
    public BridgeStaffJobDto? ContextJob { get; set; }

    [JsonPropertyName(StaffConstants.TeamType)]
    public string? Team { get; set; }

    [JsonPropertyName(StaffConstants.CoachingBadges)]
    public BridgeCoachingBadgesDto? CoachingBadges { get; set; }

    [JsonPropertyName(StaffConstants.CoachingStyle)]
    public string? CoachingStyle { get; set; }

    [JsonPropertyName(StaffConstants.BestCategory)]
    public string? BestCoachingCategory { get; set; }

    /// <summary>What the user's club pays him: the number and the game's text.</summary>
    [JsonPropertyName(ContractConstants.Wage)]
    public BridgeOptionDto? Wage { get; set; }

    [JsonPropertyName(ContractConstants.StartDate)]
    public string? ContractStart { get; set; }

    [JsonPropertyName(ContractConstants.Status)]
    public BridgeSortedValueDto? ContractStatus { get; set; }

    [JsonPropertyName(ContractConstants.Type)]
    public BridgeSortedValueDto? ContractType { get; set; }
}

/// <summary>One tab of the responsibilities screen.</summary>
internal sealed class BridgeResponsibilityTabDto
{
    [JsonPropertyName(StaffConstants.TabId)]
    public int? Id { get; set; }

    [JsonPropertyName(StaffConstants.TabName)]
    public string? Name { get; set; }
}

/// <summary>One group of a tab, for one team.</summary>
internal sealed class BridgeResponsibilityGroupDto
{
    [JsonPropertyName(StaffConstants.GroupId)]
    public int? Id { get; set; }

    [JsonPropertyName(StaffConstants.GroupName)]
    public string? Name { get; set; }

    [JsonPropertyName(StaffConstants.GroupTeamId)]
    public int? TeamId { get; set; }

    [JsonPropertyName(StaffConstants.GroupTeamName)]
    public string? TeamName { get; set; }

    [JsonPropertyName(StaffConstants.GroupTeamType)]
    public int? TeamType { get; set; }

    [JsonPropertyName(StaffConstants.GroupRecommended)]
    public bool? Recommended { get; set; }
}

/// <summary>One individual responsibility and who is in charge of it.</summary>
internal sealed class BridgeResponsibilityDto
{
    [JsonPropertyName(StaffConstants.ItemName)]
    public string? Name { get; set; }

    [JsonPropertyName(StaffConstants.UserInControl)]
    public bool? UserInControl { get; set; }

    [JsonPropertyName(StaffConstants.CanHumanChange)]
    public bool? CanChange { get; set; }

    [JsonPropertyName(StaffConstants.InChargeId)]
    public int? InChargeId { get; set; }

    [JsonPropertyName(StaffConstants.InChargeName)]
    public string? InChargeName { get; set; }

    [JsonPropertyName(StaffConstants.InChargeJob)]
    public string? InChargeJob { get; set; }
}
