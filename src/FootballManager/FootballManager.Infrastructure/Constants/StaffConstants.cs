namespace FootballManager.Infrastructure.Constants;

// The game's paths to the user's club's staff. The list is read with the user's manager and team as contexts (the
// "Team." prefix is the context), one record per person. Verified live in FM27 27.2.0: the list answers with the whole
// staff (backroom, youth coaches and the board) and every attribute record below. The responsibilities screen's own
// properties (ResponsibilityGroupList and the rest) stay pending unless that screen is open, so only three scalar
// ones are read.
internal static class StaffConstants
{
    public const string List = "Team.StaffAllList";

    public const string Job = "JobString";
    public const string ContractEnd = "FullContract.EndDate";
    public const string HasContractEnd = "FullContract.HasEndDate";

    // Attribute records: { PropertyValue, DisplayString, AttributeType, Name }.
    public const string Attacking = "AttackingAttribute";
    public const string Defending = "DefendingAttribute";
    public const string Fitness = "CoachingFitnessAttribute";
    public const string Tactical = "TacticalAttribute";
    public const string Technical = "TechnicalAttribute";
    public const string GoalkeepingCoaching = "GoalkeepingCoachingAttribute";
    public const string WorkingWithYoungsters = "WorkingWithYoungsterAttribute";
    public const string Determination = "DeterminationAttribute";
    public const string Motivating = "MotivatingAttribute";
    public const string Adaptability = "AdaptabilityAttribute";
    public const string TacticalKnowledge = "TacticalKnowledgeAttribute";
    public const string Negotiating = "NegotiatingAttribute";
    public const string Physiotherapy = "PhysiotherapyAttribute";
    public const string SportsScience = "SportsScienceAttribute";
    public const string JudgingPlayerAbility = "JudgingPlayerAbilityAttribute";
    public const string JudgingPlayerPotential = "JudgingPlayerPotentialAttribute";
    public const string JudgingStaffAbility = "JudgingStaffAbilityAttribute";

    public static readonly string[] MemberProperties =
    [
        GameConstants.UniqueId, GameConstants.Name, Job, ContractEnd, HasContractEnd, Attacking, Defending, Fitness, Tactical,
        Technical, GoalkeepingCoaching, WorkingWithYoungsters, Determination, Motivating, Adaptability, TacticalKnowledge,
        Negotiating, Physiotherapy, SportsScience, JudgingPlayerAbility, JudgingPlayerPotential, JudgingStaffAbility
    ];

    // On the user's manager. Pending (unanswered) while the responsibilities screen is closed, as read live.
    public const string AssignedToStaffCount = "ResponsibilitiesAssignedToStaffCount";
    public const string AssignedToHumanCount = "ResponsibilitiesAssignedToHumanCount";
    public const string ManagerHandlesSetPieces = "IsManagerResponsibleForSetPieces";

    public static readonly string[] ResponsibilityProperties = [AssignedToStaffCount, AssignedToHumanCount, ManagerHandlesSetPieces];
}
