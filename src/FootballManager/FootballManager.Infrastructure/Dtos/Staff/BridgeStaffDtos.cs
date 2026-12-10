using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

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

    [JsonPropertyName(StaffConstants.ContractEnd)]
    public string? ContractEnd { get; set; }

    [JsonPropertyName(StaffConstants.HasContractEnd)]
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
}

/// <summary>The responsibilities screen's counts, read from the user's manager; the game answers them only with that screen open.</summary>
internal sealed class BridgeResponsibilitiesDto
{
    [JsonPropertyName(StaffConstants.AssignedToStaffCount)]
    public int? AssignedToStaffCount { get; set; }

    [JsonPropertyName(StaffConstants.AssignedToHumanCount)]
    public int? AssignedToHumanCount { get; set; }

    [JsonPropertyName(StaffConstants.ManagerHandlesSetPieces)]
    public bool? ManagerHandlesSetPieces { get; set; }
}
