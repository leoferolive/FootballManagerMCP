namespace FootballManager.Infrastructure.Constants;

// The game's paths to the user's club's staff. The list is read with the user's manager and team as contexts (the
// "Team." prefix is the context), one record per person. Verified live in FM27 27.2.0: the list answers with the whole
// staff (backroom, youth coaches and the board) and every attribute record below. The responsibilities matrix
// is read from the game's responsibilities edit session (tabs > groups > individual responsibilities), which answers
// with its screen open or closed (verified live, FM27 27.2.0); it is only read, never changed. The job string is the game's text in
// its language, not a stable key.
internal static class StaffConstants
{
    public const string List = "Team.StaffAllList";

    public const string Job = "JobString";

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

    // The tabs (ids 0-8), each holding groups, each holding individual responsibilities; read one list per level by index.
    public const string TabList = "Club.TeamSettingsEditSession.ResponsibilityTabList";
    public const string GroupList = "ResponsibilityGroupList";
    public const string ItemList = "ResponsibilityList";

    public const string TabId = "ResponsibilityTabID";
    public const string TabName = "ResponsibilityName";
    public const string GroupId = "ResponsibilityGroupID";
    public const string GroupName = "ResponsibilityName";
    public const string GroupTeamId = "ResponsibilityGroupContextTeam.UniqueId";
    public const string GroupTeamName = "ResponsibilityGroupContextTeam.Name";
    public const string GroupTeamType = "ResponsibilityGroupTeamType";
    public const string GroupRecommended = "IsRecommendedStaffMemberInControl";
    public const string ItemName = "ResponsibilityName";
    public const string UserInControl = "IsUserInControl";
    public const string CanHumanChange = "CanHumanChange";
    public const string InChargeId = "StaffMemberInCharge.UniqueId";
    public const string InChargeName = "StaffMemberInCharge.Name";
    public const string InChargeJob = "StaffMemberInCharge.JobString";

    // The game's team type of a group's team: -1 is club-wide and 0 the first team (both reported as first team); the youth and reserve teams a positive type
    // (18 under-20, 29 under-17).
    public const int FirstTeamTypeMax = 0;

    public static readonly string[] TabProperties = [TabId, TabName];

    public static readonly string[] GroupProperties = [GroupId, GroupName, GroupTeamId, GroupTeamName, GroupTeamType, GroupRecommended];

    public static readonly string[] ItemProperties = [ItemName, UserInControl, CanHumanChange, InChargeId, InChargeName, InChargeJob];

    public static readonly string[] MemberProperties =
    [
        GameConstants.UniqueId, GameConstants.Name, Job, ContractConstants.EndDate, ContractConstants.HasEndDate, Attacking, Defending, Fitness, Tactical,
        Technical, GoalkeepingCoaching, WorkingWithYoungsters, Determination, Motivating, Adaptability, TacticalKnowledge,
        Negotiating, Physiotherapy, SportsScience, JudgingPlayerAbility, JudgingPlayerPotential, JudgingStaffAbility
    ];
}
