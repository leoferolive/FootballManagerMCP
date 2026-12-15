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

    // Port of upstream 0135048. The attribute records the fork verified live carry the "Attribute" suffix; these three follow that
    // convention (the upstream reads them bare, as plain numbers): not yet read live in this fork's 27.2.0 saves.
    public const string SetPieces = "SetPiecesAttribute";
    public const string PeopleManagement = "PeopleManagementAttribute";
    public const string AnalysingData = "AnalysingDataAttribute";

    // More of the person, as upstream's staff screens bind them (not yet read live here): age, nation, the job as a record with its
    // JobType (which names the department through the board's quotas), the team it is for, the coaching badge and style, the
    // category he is best in, and his contract with the club (the wage the club pays, its start, status and term).
    public const string Nationality = "Nation.Name";
    public const string ContextJob = "ContextJob";
    public const string TeamType = "ContextJobTeamTypeString";
    public const string CoachingBadges = "CoachingBadges";
    public const string CoachingStyle = "CoachingStyleString";
    public const string BestCategory = "BestTrainingCoachingCategoryName";

    public static readonly string[] MemberProperties =
    [
        GameConstants.UniqueId, GameConstants.Name, Job, ContractConstants.EndDate, ContractConstants.HasEndDate, Attacking, Defending, Fitness, Tactical,
        Technical, GoalkeepingCoaching, WorkingWithYoungsters, Determination, Motivating, Adaptability, TacticalKnowledge,
        Negotiating, Physiotherapy, SportsScience, JudgingPlayerAbility, JudgingPlayerPotential, JudgingStaffAbility,
        SetPieces, PeopleManagement, AnalysingData,
        GameConstants.Age, Nationality, ContextJob, TeamType, CoachingBadges, CoachingStyle, BestCategory,
        ContractConstants.Wage, ContractConstants.StartDate, ContractConstants.Status, ContractConstants.Type
    ];

    // The departments (the board's quotas): count, limit, vacancies and the board's feedback, with the jobs each holds. Read on the team.
    public const string TeamTraining = "Team.TeamTraining";
    public const string CoachAssignments = "CoachAssignments";
    public const string CoachAssignmentsList = TeamTraining + "." + CoachAssignments + ".Assignments";

    public const string CoachingSubGroup = "StaffCoachingSubGroup";
    public const string RecruitmentSubGroup = "StaffRecruitmentSubGroup";
    public const string MedicalSubGroup = "StaffMedicalSubGroup";

    public const string CoachingCount = CoachingSubGroup + ".Count";
    public const string CoachingMax = CoachingSubGroup + ".MaxValue";
    public const string CoachingVacancies = CoachingSubGroup + ".LongString";
    public const string CoachingFeedback = CoachingSubGroup + ".StaffSubGroupCountFeedbackString";
    public const string CoachingJobs = CoachingSubGroup + ".StaffSubGroupJobsData";

    public const string RecruitmentCount = RecruitmentSubGroup + ".Count";
    public const string RecruitmentMax = RecruitmentSubGroup + ".MaxValue";
    public const string RecruitmentVacancies = RecruitmentSubGroup + ".LongString";
    public const string RecruitmentFeedback = RecruitmentSubGroup + ".StaffSubGroupCountFeedbackString";
    public const string RecruitmentJobs = RecruitmentSubGroup + ".StaffSubGroupJobsData";

    public const string MedicalCount = MedicalSubGroup + ".Count";
    public const string MedicalMax = MedicalSubGroup + ".MaxValue";
    public const string MedicalVacancies = MedicalSubGroup + ".LongString";
    public const string MedicalFeedback = MedicalSubGroup + ".StaffSubGroupCountFeedbackString";
    public const string MedicalJobs = MedicalSubGroup + ".StaffSubGroupJobsData";

    public static readonly string[] SubGroupProperties =
    [
        CoachingCount, CoachingMax, CoachingVacancies, CoachingFeedback, CoachingJobs,
        RecruitmentCount, RecruitmentMax, RecruitmentVacancies, RecruitmentFeedback, RecruitmentJobs,
        MedicalCount, MedicalMax, MedicalVacancies, MedicalFeedback, MedicalJobs
    ];

    // The training coaching categories: the lead coach's rating and the workload of each, and per coach which categories he covers.
    public const string AssignmentCoachId = "Coach." + GameConstants.UniqueId;
    public const string AssignmentCoachName = "Coach." + GameConstants.Name;

    public const string AttackingTactical = "AttackingTacticalCategory";
    public const string AttackingTechnical = "AttackingTechnicalCategory";
    public const string DefendingTactical = "DefendingTacticalCategory";
    public const string DefendingTechnical = "DefendingTechnicalCategory";
    public const string PossessionTactical = "PossessionTacticalCategory";
    public const string PossessionTechnical = "PossessionTechnicalCategory";
    public const string GoalkeepingCategory = "GoalkeepingCategory";
    public const string FitnessCategory = "FitnessCategory";
    public const string SetPiecesCategory = "SetPiecesCategory";

    public static readonly string[] AssignmentProperties =
    [
        AssignmentCoachId, AssignmentCoachName,
        AttackingTactical, AttackingTechnical, DefendingTactical, DefendingTechnical,
        PossessionTactical, PossessionTechnical, GoalkeepingCategory, FitnessCategory, SetPiecesCategory
    ];
}
