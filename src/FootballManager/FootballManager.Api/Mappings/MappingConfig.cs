using FootballManager.Api.Requests.Scouting;
using FootballManager.Api.Responses.Common;
using FootballManager.Api.Responses.Competitions;
using FootballManager.Api.Responses.CostBenefit;
using FootballManager.Api.Requests.Tactics.Editing;
using FootballManager.Api.Requests.Training;
using FootballManager.Api.Responses.Database;
using FootballManager.Api.Responses.Finances;
using FootballManager.Api.Responses.Flow;
using FootballManager.Api.Responses.History;
using FootballManager.Api.Responses.Matches;
using FootballManager.Api.Responses.Messages;
using FootballManager.Api.Responses.Percentiles;
using FootballManager.Api.Responses.Players;
using FootballManager.Api.Responses.Promises;
using FootballManager.Api.Responses.Staff;
using FootballManager.Api.Responses.Replacements;
using FootballManager.Api.Responses.Scouting;
using FootballManager.Api.Responses.Status;
using FootballManager.Api.Responses.Tactics;
using FootballManager.Api.Responses.Teams;
using FootballManager.Api.Responses.Trials;
using FootballManager.Api.Responses.Tactics.Effectiveness;
using FootballManager.Api.Responses.Training;
using FootballManager.Api.Responses.Transfers;
using FootballManager.Domain.Common;
using FootballManager.Domain.Competitions;
using FootballManager.Domain.CostBenefit;
using FootballManager.Domain.Database;
using FootballManager.Domain.Finances;
using FootballManager.Domain.Flow;
using FootballManager.Domain.History;
using FootballManager.Domain.Matches;
using FootballManager.Domain.Percentiles;
using FootballManager.Domain.Messages;
using FootballManager.Domain.Players;
using FootballManager.Domain.Promises;
using FootballManager.Domain.Staff;
using FootballManager.Domain.Replacements;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Status;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Tactics.Editing;
using FootballManager.Domain.Tactics.Effectiveness;
using FootballManager.Domain.Teams;
using FootballManager.Domain.Training;
using FootballManager.Domain.Transfers;
using Mapster;

namespace FootballManager.Api.Mappings;

public class MappingConfig
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<Squad, SquadResponse>();

        config.NewConfig<PlayerRegistration, PlayerRegistrationResponse>()
            .Map(dest => dest.Status, src => src.Status.ToString())
            .Map(dest => dest.IsNextMatchCompetition, src => src.IsNextMatchCompetition ? true : (bool?)null);

        config.NewConfig<CompetitionRegistration, CompetitionRegistrationResponse>()
            .Map(dest => dest.IsNextMatchCompetition, src => src.IsNextMatchCompetition ? true : (bool?)null);

        config.NewConfig<SlotPosition, SlotPositionResponse>()
            .Map(dest => dest.PositionInferred, src => src.PositionInferred ? true : (bool?)null);

        config.NewConfig<Player, PlayerResponse>()
            .Map(dest => dest.Statuses, src => src.Statuses.Count > 0 ? src.Statuses : null)
            .Map(dest => dest.IsOnLoanIn, src => src.IsOnLoanIn ? true : (bool?)null)
            .Map(dest => dest.Registrations, src => src.Registrations.Count > 0 ? src.Registrations : null)
            .Map(dest => dest.Suspensions, src => src.Suspensions.Count > 0 ? src.Suspensions : null)
            .Map(dest => dest.Discipline, src => src.Discipline.Count > 0 ? src.Discipline : null)
            .Map(dest => dest.NextMatch, src => src.StatusesUnread ? null : NextMatchAvailability.Of(src))
            .Map(dest => dest.Attributes, src => GroupAttributes(src.Attributes))
            .Map(dest => dest.StatGroups, src => NameStatGroups(src.StatGroups));

        // Empty lists are left out: a contract read without bonuses or clauses has none to show.
        config.NewConfig<PlayerContract, PlayerContractResponse>()
            .Map(dest => dest.Bonuses, src => src.Bonuses != null && src.Bonuses.Count > 0 ? src.Bonuses : null)
            .Map(dest => dest.Clauses, src => src.Clauses != null && src.Clauses.Count > 0 ? src.Clauses : null);

        config.NewConfig<PlayerLoan, PlayerLoanResponse>()
            .Map(dest => dest.Terms, src => src.Terms != null && src.Terms.Count > 0 ? src.Terms : null)
            .Map(dest => dest.Options, src => src.Options != null && src.Options.Count > 0 ? src.Options : null);

        Rounded(config.NewConfig<PlayerSeasonStats, PlayerSeasonStatsResponse>());

        config.NewConfig<SquadDepth, SquadDepthResponse>()
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        // A candidate's fitness and availability are the squad player's, read the way get_squad reads them.
        config.NewConfig<DepthCandidate, DepthCandidateResponse>()
            .Map(dest => dest.Condition, src => src.Player == null ? null : src.Player.Condition)
            .Map(dest => dest.MatchSharpness, src => src.Player == null ? null : src.Player.MatchSharpness)
            .Map(dest => dest.IsInjured, src => src.Player != null && src.Player.IsInjured ? true : (bool?)null)
            .Map(dest => dest.IsStarter, src => src.IsStarter ? true : (bool?)null)
            .Map(dest => dest.NextMatch, src => src.Player == null || src.Player.StatusesUnread ? null : NextMatchAvailability.Of(src.Player));

        config.NewConfig<PercentileReport, PercentileReportResponse>()
            .Map(dest => dest.NotFound, src => src.NotFound.Count > 0 ? src.NotFound : null)
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        config.NewConfig<PlayerPercentiles, PlayerPercentilesResponse>()
            .Map(dest => dest.Metrics, src => src.Metrics.Count > 0 ? src.Metrics : null)
            .Map(dest => dest.Unavailable, src => src.Unavailable.Count > 0 ? src.Unavailable : null);

        config.NewConfig<PercentileMetric, PercentileMetricResponse>()
            .Map(dest => dest.Value, src => Math.Round(src.Value, 3))
            .Map(dest => dest.Median, src => Math.Round(src.Median, 3))
            .Map(dest => dest.Percentile, src => src.Percentile == null ? null : (double?)Math.Round(src.Percentile.Value, 1))
            .Map(dest => dest.LowerIsBetter, src => src.LowerIsBetter ? true : (bool?)null)
            .Map(dest => dest.Rough, src => src.Rough ? true : (bool?)null);

        config.NewConfig<SquadCostBenefit, SquadCostBenefitResponse>()
            .Map(dest => dest.RawUnit, src => MoneyValue.RawUnit)
            .Map(dest => dest.Method, src => SquadCostBenefit.Method)
            .Map(dest => dest.AgeStages, src => AgeStages.Description)
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        config.NewConfig<PlayerCostBenefit, PlayerCostBenefitResponse>()
            .Map(dest => dest.PerformanceScore, src => src.PerformanceScore == null ? null : (double?)Math.Round(src.PerformanceScore.Value, 1))
            .Map(dest => dest.WageVsSquadMedian, src => src.WageVsSquadMedian == null ? null : (double?)Math.Round(src.WageVsSquadMedian.Value, 4))
            .Map(dest => dest.WagePercentileInSquad, src => src.WagePercentileInSquad == null ? null : (double?)Math.Round(src.WagePercentileInSquad.Value, 1))
            .Map(dest => dest.PerformancePercentileInSquad, src => src.PerformancePercentileInSquad == null ? null : (double?)Math.Round(src.PerformancePercentileInSquad.Value, 1))
            .Map(dest => dest.ValueGap, src => src.ValueGap == null ? null : (double?)Math.Round(src.ValueGap.Value, 1));

        config.NewConfig<ReplacementAudit, ReplacementAuditResponse>()
            .Map(dest => dest.RawUnit, src => MoneyValue.RawUnit)
            .Map(dest => dest.Method, src => ReplacementAudit.Method)
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        config.NewConfig<ReplacementMetric, ReplacementMetricResponse>()
            .Map(dest => dest.LowerIsBetter, src => src.LowerIsBetter ? true : (bool?)null);

        // Scores as a rating: the game's text by default, a number or {min, max} with numericRatings=true (see RatingResponse).
        // Positions as FM writes them: "DCL". Mapster inlines these, null sources included.
        config.NewConfig<Rating, RatingResponse>()
            .Map(dest => dest.Min, src => src.Min)
            .Map(dest => dest.Max, src => src.Max);

        config.NewConfig<TacticalPosition, string?>()
            .MapWith(src => src == null ? null : src.Code);

        config.NewConfig<TeamTactics, TeamTacticsResponse>()
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        config.NewConfig<SetPieces, SetPiecesResponse>()
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        config.NewConfig<TacticalEffectiveness, TacticalEffectivenessResponse>()
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        // A request leaves out what it doesn't change; an edit takes that as nothing to change.
        config.NewConfig<SetTacticRequest, TacticChanges>()
            .Map(dest => dest.TeamInstructions, src => src.TeamInstructions ?? new Dictionary<string, string>())
            .Map(dest => dest.Lineup, src => src.Lineup ?? new List<LineupChangeRequest>());

        config.NewConfig<SetSetPiecesRequest, SetPieceChanges>()
            .Map(dest => dest.Takers, src => src.Takers ?? new List<TakerListRequest>())
            .Map(dest => dest.Assistant, src => src.Assistant ?? new List<AssistantRequest>())
            .Map(dest => dest.Instructions, src => src.Instructions ?? new List<InstructionRequest>())
            .Map(dest => dest.Moves, src => src.Moves ?? new List<SpotMoveRequest>());

        RegisterMatches(config);
        RegisterLiveMatch(config);
        RegisterScouting(config);
        RegisterMessages(config);
        RegisterFlow(config);
        RegisterTraining(config);
        RegisterCompetitions(config);
        RegisterStatus(config);
        RegisterFinances(config);
        RegisterStaff(config);
        RegisterPromises(config);
        RegisterTransfers(config);
        RegisterHistory(config);

        config.NewConfig<DatabaseSearch, DatabaseSearchResponse>()
            .Map(dest => dest.Count, src => src.Results.Count);
    }

    // Flags that only repeat the usual case are left out: most sessions can't be changed, most players' intensity is
    // set by hand, and their focus and intensity are the user's to set. A request leaves out what it doesn't change.
    private static void RegisterTraining(TypeAdapterConfig config)
    {
        config.NewConfig<TrainingSession, TrainingSessionResponse>()
            .Map(dest => dest.CanEdit, src => src.CanEdit ? true : (bool?)null);

        config.NewConfig<PlayerTraining, PlayerTrainingResponse>()
            .Map(dest => dest.IntensityIsAutomatic, src => src.IntensityIsAutomatic ? true : (bool?)null)
            .Map(dest => dest.FocusLocked, src => src.CanEditFocus ? (bool?)null : true)
            .Map(dest => dest.IntensityLocked, src => src.CanEditIntensity ? (bool?)null : true)
            .Map(dest => dest.PositionLocked, src => src.CanEditPosition ? (bool?)null : true)
            .Map(dest => dest.OutOfPossessionRoleLocked, src => src.CanEditOutOfPossessionRole ? (bool?)null : true);

        config.NewConfig<PlayerTrainingChange, PlayerTrainingChangeResponse>()
            .Map(dest => dest.PositionRole, src => src.PositionRole == null
                ? null
                : new TextChangeResponse { From = src.PositionRole.From!.Name, To = src.PositionRole.To!.Name, Done = src.PositionRole.Done });

        config.NewConfig<SessionChange, SessionChangeResponse>()
            .Map(dest => dest.From, src => src.Change.From)
            .Map(dest => dest.To, src => src.Change.To)
            .Map(dest => dest.Done, src => src.Change.Done);

        config.NewConfig<TrainingChanges, TrainingChangesResponse>()
            .Map(dest => dest.Notes, src => src.Notes.Count > 0 ? src.Notes : null);

        config.NewConfig<SetTrainingRequest, TrainingEdits>()
            .Map(dest => dest.Players, src => src.Players ?? new List<PlayerTrainingRequest>())
            .Map(dest => dest.Sessions, src => src.Sessions ?? new List<SessionRequest>());
    }

    // The API's own version isn't something the game says: it comes from this assembly (without the build's commit hash).
    private static void RegisterStatus(TypeAdapterConfig config)
    {
        config.NewConfig<GameStatus, GameStatusResponse>()
            .Map(dest => dest.Api, src => new ApiInfoResponse { Version = ApiBuildInfo.Version });
    }

    // A player's stats come keyed by stat, which reads shorter than a list in long player lists.
    private static void RegisterCompetitions(TypeAdapterConfig config)
    {
        config.NewConfig<List<CompetitionInfo>, CompetitionListResponse>()
            .Map(dest => dest.Competitions, src => src);

        config.NewConfig<CompetitionInfo, CompetitionResponse>()
            .Map(dest => dest.IsUserLeague, src => src.IsUserLeague ? true : (bool?)null);

        config.NewConfig<ExpiringContracts, ExpiringContractsResponse>()
            .Map(dest => dest.Count, src => src.Teams.Sum(team => team.Players.Count))
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        config.NewConfig<ContractedPlayer, ContractedPlayerResponse>()
            .Map(dest => dest.PlayerId, src => src.Id)
            .Map(dest => dest.PositionCodes, src => src.Positions);

        config.NewConfig<CompetitionPlayer, CompetitionPlayerResponse>()
            .Map(dest => dest.PositionCodes, src => src.Positions)
            .Map(dest => dest.Stats, src => src.Stats.ToDictionary(
                stat => stat.Stat.ToString(),
                stat => stat.Adapt<CompetitionStatValueResponse>()));
    }

    // Flags and lists that only repeat the usual case are left out; the figures are rounded as the game shows them.
    private static void RegisterHistory(TypeAdapterConfig config)
    {
        config.NewConfig<PlayerHistoryReport, PlayerHistoryReportResponse>()
            .Map(dest => dest.RawUnit, src => src.Players.Any(player => player.Seasons.Any(season => season.TransferFee != null)) ? MoneyValue.RawUnit : null)
            .Map(dest => dest.NotFound, src => src.NotFound.Count > 0 ? src.NotFound : null)
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        Rounded(config.NewConfig<PlayerHistory, PlayerHistoryResponse>())
            .Map(dest => dest.Hidden, src => src.Hidden ? true : (bool?)null);

        Rounded(config.NewConfig<PlayerSeasonLine, PlayerSeasonLineResponse>());
        Rounded(config.NewConfig<PlayerCareerTotals, PlayerCareerTotalsResponse>());
    }

    // The raw numbers' unit isn't confirmed: the response says so next to them.
    private static void RegisterFinances(TypeAdapterConfig config)
    {
        // The details' lists are left out when empty (a board that hides a screen, or nothing to list).
        config.NewConfig<ClubFinances, ClubFinancesResponse>()
            .Map(dest => dest.RawUnit, src => ClubFinances.RawUnit)
            .Map(dest => dest.TransferClauses, src => src.TransferClauses.Count > 0 ? src.TransferClauses : null)
            .Map(dest => dest.Projections, src => src.Projections.Count > 0 ? src.Projections : null);

        config.NewConfig<WageBudget, WageBudgetResponse>()
            .Map(dest => dest.BySquadStatus, src => src.BySquadStatus.Count > 0 ? src.BySquadStatus : null);

        config.NewConfig<FinancePeriod, FinancePeriodResponse>()
            .Map(dest => dest.IncomeLines, src => src.IncomeLines.Count > 0 ? src.IncomeLines : null)
            .Map(dest => dest.ExpenditureLines, src => src.ExpenditureLines.Count > 0 ? src.ExpenditureLines : null);

        config.NewConfig<ClubDebts, ClubDebtsResponse>()
            .Map(dest => dest.Loans, src => src.Loans.Count > 0 ? src.Loans : null)
            .Map(dest => dest.Instalments, src => src.Instalments.Count > 0 ? src.Instalments : null);

        config.NewConfig<SquadStatusWages, SquadStatusWagesResponse>()
            .Map(dest => dest.IsOverWages, src => src.IsOverWages ? true : (bool?)null);
    }

    // The count is the list's size; the concerns are left out when they weren't read, the warnings when empty.
    private static void RegisterPromises(TypeAdapterConfig config)
    {
        config.NewConfig<PromiseReport, PromiseReportResponse>()
            .Map(dest => dest.Count, src => src.Promises.Count)
            .Map(dest => dest.Concerns, src => src.ConcernsRead ? src.Concerns : null)
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);
    }

    // The staff's count is the list's size; warnings are left out when empty.
    private static void RegisterStaff(TypeAdapterConfig config)
    {
        config.NewConfig<ClubStaff, ClubStaffResponse>()
            .Map(dest => dest.Count, src => src.Members.Count)
            .Map(dest => dest.Departments, src => src.Departments.Count > 0 ? src.Departments : null)
            .Map(dest => dest.CoachingCategories, src => src.CoachingCategories.Count > 0 ? src.CoachingCategories : null)
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        config.NewConfig<StaffMember, StaffMemberResponse>()
            .Map(dest => dest.Department, src => src.Department == null ? null : src.Department.ToString())
            .Map(dest => dest.CoachingAssignments, src => src.CoachingAssignments.Count > 0 ? src.CoachingAssignments : null);

        config.NewConfig<StaffDepartmentSummary, StaffDepartmentSummaryResponse>()
            .Map(dest => dest.Department, src => src.Department.ToString());

        config.NewConfig<CoachingCategory, CoachingCategoryResponse>()
            .Map(dest => dest.Workload, src => src.Workload == null ? null : src.Workload.ToString())
            .Map(dest => dest.Coaches, src => src.Coaches.Count > 0 ? src.Coaches : null);

        config.NewConfig<StaffResponsibilities, StaffResponsibilitiesResponse>()
            .Map(dest => dest.Tabs, src => src.Available ? src.Tabs : null);
    }

    // The raw numbers' unit isn't confirmed: the response says so next to them. Warnings are left out when empty.
    private static void RegisterTransfers(TypeAdapterConfig config)
    {
        config.NewConfig<TransferStatusReport, TransferStatusResponse>()
            .Map(dest => dest.RawUnit, src => TransferStatusReport.RawUnit)
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);
    }

    // A message's flags are left out when false, except whether it's been read.
    private static void RegisterMessages(TypeAdapterConfig config)
    {
        config.NewConfig<Inbox, InboxResponse>()
            .Map(dest => dest.Count, src => src.Messages.Count);

        config.NewConfig<InboxMessage, InboxMessageResponse>()
            .Map(dest => dest.IsImportant, src => src.IsImportant ? true : (bool?)null)
            .Map(dest => dest.IsPriority, src => src.IsPriority ? true : (bool?)null)
            .Map(dest => dest.CanReply, src => src.CanReply ? true : (bool?)null)
            .Map(dest => dest.HasReplied, src => src.HasReplied ? true : (bool?)null)
            .Map(dest => dest.MustReply, src => src.MustReply ? true : (bool?)null)
            .Map(dest => dest.IsForwarded, src => src.IsForwarded ? true : (bool?)null)
            .Map(dest => dest.IsOpen, src => src.IsOpen ? true : (bool?)null);

        config.NewConfig<MessageReplyOption, ReplyOptionResponse>()
            .Map(dest => dest.IsDisabled, src => src.IsDisabled ? true : (bool?)null)
            .Map(dest => dest.IsRecommended, src => src.IsRecommended ? true : (bool?)null);

        config.NewConfig<MessageReplyChange, MessageReplyResponse>()
            .Map(dest => dest.Title, src => string.IsNullOrEmpty(src.Title) ? null : src.Title)
            .Map(dest => dest.HasReplied, src => src.Applied ? src.HasReplied : (bool?)null)
            .Map(dest => dest.LatestResponse, src => src.Applied && !string.IsNullOrEmpty(src.LatestResponse) ? src.LatestResponse : null)
            .Map(dest => dest.WirePlan, src => src.Applied ? null : src.WirePlan)
            .Map(dest => dest.Notes, src => src.Notes.Count > 0 ? src.Notes : null);
    }

    // The flow: dates stay dates, a state the game didn't answer is left out, and empty lists and flags that only repeat
    // the usual case are not sent.
    private static void RegisterFlow(TypeAdapterConfig config)
    {
        config.NewConfig<FlowSnapshot, FlowSnapshotResponse>()
            .Map(dest => dest.NextMatch, src => src.NextMatchDate)
            .Map(dest => dest.NoMatchAhead, src => src.NoFixture ? true : (bool?)null);

        config.NewConfig<ContinueRun, ContinueGameResponse>()
            .Map(dest => dest.Until, src => src.Until.ToString())
            .Map(dest => dest.StoppedBecause, src => src.StoppedBecause.ToString())
            .Map(dest => dest.NewMessages, src => src.NewMessages.Count > 0 ? src.NewMessages : null)
            .Map(dest => dest.Results, src => src.Results.Count > 0 ? src.Results : null)
            .Map(dest => dest.Notes, src => src.Notes.Count > 0 ? src.Notes : null)
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);
    }

    // Flags and empty lists that only repeat the usual case are left out, keeping long player lists short.
    private static void RegisterScouting(TypeAdapterConfig config)
    {
        config.NewConfig<Shortlist, ShortlistResponse>()
            .Map(dest => dest.IsDefault, src => src.IsDefault ? true : (bool?)null)
            .Map(dest => dest.IsSelected, src => src.IsSelected ? true : (bool?)null);

        config.NewConfig<ScoutedPlayerList, ScoutedPlayerListResponse>()
            .Map(dest => dest.Count, src => src.Players.Count)
            .Map(dest => dest.HiddenDataMasked, src => src.HiddenDataMasked ? true : (bool?)null);

        config.NewConfig<ScoutedPlayer, ScoutedPlayerResponse>()
            .Map(dest => dest.KnowledgeLevel, src => src.KnowledgeLevel == null ? null : $"{src.KnowledgeLevel}/{src.KnowledgeMax}")
            .Map(dest => dest.IsShortlisted, src => src.IsShortlisted ? true : (bool?)null)
            .Map(dest => dest.IsBeingScouted, src => src.IsBeingScouted ? true : (bool?)null)
            .Map(dest => dest.Statuses, src => src.Statuses.Count > 0 ? src.Statuses : null)
            .Map(dest => dest.Attributes, src => GroupAttributes(src.Attributes))
            .Map(dest => dest.StatGroups, src => NameStatGroups(src.StatGroups));

        // A profile is a scouted player (the same fields, named the same) with the bio and the contract on top.
        config.NewConfig<PlayerProfile, PlayerProfileResponse>()
            .Inherits<ScoutedPlayer, ScoutedPlayerResponse>()
            .Map(dest => dest.IsOwnClub, src => src.IsOwnClub ? true : (bool?)null)
            .Map(dest => dest.PositionCodes, src => src.PositionCodes)
            .Map(dest => dest.Traits, src => src.Traits.Count > 0 ? src.Traits : null)
            .Map(dest => dest.IsInjured, src => src.IsInjured ? true : (bool?)null)
            .Map(dest => dest.HiddenDataMasked, src => src.HiddenDataMasked ? true : (bool?)null)
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        config.NewConfig<ScoutReport, ScoutReportResponse>()
            .Map(dest => dest.Pros, src => src.Pros.Count > 0 ? src.Pros : null)
            .Map(dest => dest.Cons, src => src.Cons.Count > 0 ? src.Cons : null);

        // A request leaves out what it doesn't set: no areas, any position.
        config.NewConfig<CreateFocusRequest, FocusBrief>()
            .Map(dest => dest.Areas, src => src.Areas ?? new List<string>())
            .Map(dest => dest.Positions, src => src.Positions ?? new List<string>());

        // A search request leaves out what it doesn't filter on.
        config.NewConfig<RunPlayerSearchRequest, PlayerSearchCriteria>()
            .Map(dest => dest.QuickFilters, src => src.QuickFilters ?? new List<SearchQuickFilter>())
            .Map(dest => dest.Positions, src => src.Positions ?? new List<PitchPosition>())
            .Map(dest => dest.Conditions, src => src.Conditions ?? new List<SearchCondition>())
            .Map(dest => dest.KeepExistingConditions, src => src.KeepExistingConditions == true);

        config.NewConfig<PlayerSearchCriteria, PlayerSearchCriteriaResponse>()
            .Map(dest => dest.Conditions, src => src.Conditions.Count > 0 ? src.Conditions : null)
            .Map(dest => dest.KeepExistingConditions, src => src.KeepExistingConditions ? true : (bool?)null)
            .Map(dest => dest.QuickFilters, src => src.QuickFilters.Count > 0 ? src.QuickFilters : null)
            .Map(dest => dest.Positions, src => src.Positions.Count > 0 ? src.Positions : null);

        config.NewConfig<PlayerSearchChange, PlayerSearchChangeResponse>()
            .Map(dest => dest.Notes, src => src.Notes.Count > 0 ? src.Notes : null);

        config.NewConfig<FocusCreation, FocusCreationResponse>()
            .Map(dest => dest.Planned, src => src.Draft)
            .Map(dest => dest.Notes, src => src.Notes.Count > 0 ? src.Notes : null);

        config.NewConfig<FocusDraft, FocusDraftResponse>()
            .Map(dest => dest.Areas, src => src.Areas.Count > 0 ? src.Areas.Select(a => a.Display).ToList() : null)
            .Map(dest => dest.Positions, src => src.Positions.Count > 0 ? src.Positions.Select(p => p.Code).ToList() : null);

        config.NewConfig<RecruitmentFocus, RecruitmentFocusResponse>()
            .Map(dest => dest.ShowsRemovedFocus, src => src.ShowsRemovedFocus ? true : (bool?)null)
            .Map(dest => dest.IsComplete, src => src.IsComplete ? true : (bool?)null)
            .Map(dest => dest.IsStruggling, src => src.IsStruggling ? true : (bool?)null)
            .Map(dest => dest.Positions, src => src.Positions.Count > 0 ? src.Positions.Select(p => p.Code).ToList() : null)
            .Map(dest => dest.OutOfPossessionPositions, src => src.OutOfPossessionPositions.Count > 0
                ? src.OutOfPossessionPositions.Select(p => p.Code).ToList()
                : null);

        // Money stays in the game's own unit; the response names it.
        config.NewConfig<ScoutingBudget, ScoutingBudgetResponse>()
            .Map(dest => dest.Currency, src => ScoutingBudget.Currency);

        config.NewConfig<PlayerScoutingChange, PlayerScoutingChangeResponse>()
            .Map(dest => dest.ConfirmationIsWarning, src => src.ConfirmationIsWarning ? true : (bool?)null)
            .Map(dest => dest.Unconfirmed, src => src.Unconfirmed ? true : (bool?)null);

        // Every player of a team gets the same scout and duration, and mostly the same confirmation: they're given
        // once, and a player's own confirmation only when it says something else.
        config.NewConfig<TeamScoutingChange, TeamScoutingChangeResponse>()
            .Map(dest => dest.Count, src => src.Players.Count)
            .Map(dest => dest.Choice, src => src.Players.Count > 0 ? src.Players[0].Choice : null)
            .Map(dest => dest.Confirmation, src => src.Players.Count > 0 ? src.Players[0].Confirmation : null)
            .Map(dest => dest.Notes, src => src.Notes.Count > 0 ? src.Notes : null)
            .AfterMapping((src, dest) =>
            {
                for (var i = 0; i < dest.Players.Count && i < src.Players.Count; i++)
                {
                    if (SameConfirmation(src.Players[i], src.Players[0]))
                    {
                        dest.Players[i].Confirmation = null;
                    }
                }
            });

        config.NewConfig<PlayerScoutingChange, TeamScoutedPlayerResponse>()
            .Map(dest => dest.Name, src => src.PlayerName)
            .Map(dest => dest.Unconfirmed, src => src.Unconfirmed ? true : (bool?)null);

        config.NewConfig<SkippedPlayer, SkippedPlayerResponse>()
            .Map(dest => dest.Name, src => src.PlayerName);

        // As for a team's scouting: the entry and confirmation are given once, a player's own only when they differ.
        config.NewConfig<TrialChanges, TrialChangesResponse>()
            .Map(dest => dest.Count, src => src.Players.Count)
            .Map(dest => dest.Choice, src => src.Players.Count > 0 ? src.Players[0].Choice : null)
            .Map(dest => dest.Confirmation, src => src.Players.Count > 0 ? src.Players[0].Confirmation : null)
            .Map(dest => dest.Skipped, src => src.Skipped.Count > 0 ? src.Skipped : null)
            .Map(dest => dest.NotFound, src => src.NotFound.Count > 0 ? src.NotFound : null)
            .Map(dest => dest.Notes, src => src.Notes.Count > 0 ? src.Notes : null)
            .AfterMapping((src, dest) =>
            {
                for (var i = 0; i < dest.Players.Count && i < src.Players.Count; i++)
                {
                    if (SameConfirmation(src.Players[i], src.Players[0]))
                    {
                        dest.Players[i].Confirmation = null;
                    }

                    if (src.Players[i].Choice == src.Players[0].Choice)
                    {
                        dest.Players[i].Choice = null;
                    }
                }
            });

        // As for a team's scouting: the entry and confirmation are given once, a player's own only when they differ.
        config.NewConfig<ShortlistChanges, ShortlistChangesResponse>()
            .Map(dest => dest.Count, src => src.Players.Count)
            .Map(dest => dest.Choice, src => src.Players.Count > 0 ? src.Players[0].Choice : null)
            .Map(dest => dest.Confirmation, src => src.Players.Count > 0 ? src.Players[0].Confirmation : null)
            .Map(dest => dest.Skipped, src => src.Skipped.Count > 0 ? src.Skipped : null)
            .Map(dest => dest.NotFound, src => src.NotFound.Count > 0 ? src.NotFound : null)
            .Map(dest => dest.Notes, src => src.Notes.Count > 0 ? src.Notes : null)
            .AfterMapping((src, dest) =>
            {
                for (var i = 0; i < dest.Players.Count && i < src.Players.Count; i++)
                {
                    if (SameConfirmation(src.Players[i], src.Players[0]))
                    {
                        dest.Players[i].Confirmation = null;
                    }

                    if (src.Players[i].Choice == src.Players[0].Choice)
                    {
                        dest.Players[i].Choice = null;
                    }
                }
            });

        config.NewConfig<PlayerScoutingChange, ShortlistedPlayerResponse>()
            .Map(dest => dest.Name, src => src.PlayerName)
            .Map(dest => dest.Unconfirmed, src => src.Unconfirmed ? true : (bool?)null);

        config.NewConfig<TransferStatusChanges, TransferStatusChangesResponse>()
            .Map(dest => dest.TransferStatus, src => src.Transfer)
            .Map(dest => dest.LoanStatus, src => src.Loan)
            .Map(dest => dest.Count, src => src.Players.Count)
            .Map(dest => dest.Skipped, src => src.Skipped.Count > 0 ? src.Skipped : null)
            .Map(dest => dest.NotFound, src => src.NotFound.Count > 0 ? src.NotFound : null)
            .Map(dest => dest.Notes, src => src.Notes.Count > 0 ? src.Notes : null);

        config.NewConfig<TransferStatusChange, TransferStatusPlayerResponse>()
            .Map(dest => dest.Name, src => src.PlayerName)
            .Map(dest => dest.Unconfirmed, src => src.Unconfirmed ? true : (bool?)null);

        config.NewConfig<PlayerScoutingChange, TrialPlayerResponse>()
            .Map(dest => dest.Name, src => src.PlayerName)
            .Map(dest => dest.Unconfirmed, src => src.Unconfirmed ? true : (bool?)null);
    }

    // The game names the player in his confirmation: two say the same when they do with the names left out.
    private static bool SameConfirmation(PlayerScoutingChange player, PlayerScoutingChange first)
    {
        return WithoutName(player) == WithoutName(first);
    }

    // string.Replace refuses an empty name.
    private static string? WithoutName(PlayerScoutingChange player)
    {
        return string.IsNullOrEmpty(player.PlayerName)
            ? player.Confirmation
            : player.Confirmation?.Replace(player.PlayerName, string.Empty);
    }

    // A match reads from the user's side: "for" is their team, "against" the opponent.
    private static void RegisterMatches(TypeAdapterConfig config)
    {
        Rounded(config.NewConfig<MatchSummary, MatchSummaryResponse>())
            .Map(dest => dest.IsFriendly, src => src.IsFriendly ? true : (bool?)null)
            .Map(dest => dest.Opponent, src => src.Them.TeamName)
            .Map(dest => dest.OpponentLeaguePosition, src => src.Them.LeaguePosition)
            .Map(dest => dest.GoalsFor, src => src.Us.Goals)
            .Map(dest => dest.GoalsAgainst, src => src.Them.Goals)
            .Map(dest => dest.ExpectedGoalsFor, src => src.Us.ExpectedGoals)
            .Map(dest => dest.ExpectedGoalsAgainst, src => src.Them.ExpectedGoals)
            .Map(dest => dest.Possession, src => src.Us.Possession)
            .Map(dest => dest.ShotsFor, src => src.Us.Shots)
            .Map(dest => dest.ShotsAgainst, src => src.Them.Shots)
            .Map(dest => dest.ShotsOnTargetFor, src => src.Us.ShotsOnTarget)
            .Map(dest => dest.ShotsOnTargetAgainst, src => src.Them.ShotsOnTarget);

        config.NewConfig<SeasonMatches, SeasonMatchesResponse>()
            .Map(dest => dest.Warnings, src => src.Warnings.Count > 0 ? src.Warnings : null);

        // Left out when the game answered every value.
        config.NewConfig<TeamReport, TeamReportResponse>()
            .Map(dest => dest.Unanswered, src => src.Unanswered.Count > 0 ? src.Unanswered : null);

        Rounded(config.NewConfig<MatchRecord, MatchRecordResponse>());
        Rounded(config.NewConfig<TeamMatchStats, TeamMatchStatsResponse>());
        Rounded(config.NewConfig<PlayerMatchStats, PlayerMatchStatsResponse>());
        // Flags are left out when false.
        Rounded(config.NewConfig<MatchLineupPlayer, MatchLineupPlayerResponse>())
            .Map(dest => dest.WentOffInjured, src => src.WentOffInjured ? true : (bool?)null)
            .Map(dest => dest.YellowCard, src => src.YellowCard ? true : (bool?)null)
            .Map(dest => dest.RedCard, src => src.RedCard ? true : (bool?)null);

        config.NewConfig<MatchSubstitution, MatchSubstitutionResponse>()
            .Map(dest => dest.Injury, src => src.Injury ? true : (bool?)null)
            .Map(dest => dest.Uncertain, src => src.Uncertain ? true : (bool?)null);
        Rounded(config.NewConfig<PlayerOfTheMatch, PlayerOfTheMatchResponse>());

        // An ordinary goal needs no kind.
        config.NewConfig<MatchGoal, MatchGoalResponse>()
            .Map(dest => dest.Kind, src => src.Kind == GoalKind.Goal ? (GoalKind?)null : src.Kind);
        config.NewConfig<MatchRedCard, MatchRedCardResponse>();
        config.NewConfig<PenaltyShootout, PenaltyShootoutResponse>();
        config.NewConfig<PenaltyKick, PenaltyKickResponse>();

        // What didn't happen, or what the game no longer keeps, is left out.
        config.NewConfig<MatchDetail, MatchDetailResponse>()
            .Map(dest => dest.RedCards, src => src.RedCards, src => src.RedCards.Count > 0)
            .Map(dest => dest.LineupRearranged, src => src.LineupRearranged ? true : (bool?)null)
            .Map(dest => dest.Analysis, src => src.Analysis, src => src.Analysis.Count > 0);

        Rounded(config.NewConfig<StyleAverages, StyleAveragesResponse>());
    }

    // A match in progress: what is zero, false or none is left out; the notes only come with a match to read.
    private static void RegisterLiveMatch(TypeAdapterConfig config)
    {
        Rounded(config.NewConfig<LiveMatchStats, LiveMatchStatsResponse>());

        Rounded(config.NewConfig<LiveMatchPlayer, LiveMatchPlayerResponse>())
            .Map(dest => dest.IsCaptain, src => src.IsCaptain ? true : (bool?)null)
            .Map(dest => dest.Goals, src => src.Goals > 0 ? src.Goals : (int?)null)
            .Map(dest => dest.Assists, src => src.Assists > 0 ? src.Assists : (int?)null)
            .Map(dest => dest.YellowCard, src => src.YellowCard ? true : (bool?)null)
            .Map(dest => dest.RedCard, src => src.RedCard ? true : (bool?)null);

        config.NewConfig<LiveMatchTeam, LiveMatchTeamResponse>()
            .Map(dest => dest.Players, src => src.Players, src => src.Players.Count > 0);

        config.NewConfig<LiveMatch, LiveMatchResponse>()
            .Map(dest => dest.Score, src => src.HomeGoals == null || src.AwayGoals == null
                ? null
                : new LiveScoreResponse { Home = src.HomeGoals.Value, Away = src.AwayGoals.Value })
            .Map(dest => dest.StatsNote, src => src.InMatch ? LiveMatchNotes.Stats : null)
            .Map(dest => dest.Unavailable, src => src.InMatch ? LiveMatchNotes.Unavailable.ToList() : null)
            .Map(dest => dest.Warnings, src => src.Warnings, src => src.Warnings.Count > 0);
    }

    // The game keeps full precision; two decimals is all a reader needs.
    private static TypeAdapterSetter<TSource, TDestination> Rounded<TSource, TDestination>(
        TypeAdapterSetter<TSource, TDestination> setter)
    {
        return setter
            .AddDestinationTransform((double value) => Math.Round(value, 2))
            .AddDestinationTransform((double? value) => value.HasValue ? Math.Round(value.Value, 2) : value);
    }

    // "usage" first, then each group in camelCase, per-90 rates to three decimals and percentages to two.
    public static Dictionary<string, object>? NameStatGroups(PlayerSeasonDetail? detail)
    {
        if (detail is null)
        {
            return null;
        }

        var named = new Dictionary<string, object>
        {
            ["usage"] = new PlayerUsageResponse
            {
                Appearances = detail.Usage.Appearances,
                Minutes = detail.Usage.Minutes,
                Detailed = detail.Usage.Detailed,
                DistanceKmPer90 = detail.Usage.DistanceKmPer90 is { } km ? Math.Round(km, 2) : null,
                StartingAppearances = detail.Usage.StartingAppearances,
                SubAppearances = detail.Usage.SubAppearances,
                PlayerOfTheMatchAwards = detail.Usage.PlayerOfTheMatchAwards,
                AverageRating = detail.Usage.AverageRating is { } rating ? Math.Round(rating, 2) : null,
                HeightCm = detail.Usage.HeightCm
            }
        };

        foreach (var (group, stats) in detail.Groups)
        {
            named[CamelCase(group.ToString())] = stats.ToDictionary(
                stat => CamelCase(stat.Key),
                stat => Math.Round(stat.Value, stat.Key.EndsWith("Percentage", StringComparison.Ordinal) ? 2 : 3));
        }

        return named;
    }

    private static string CamelCase(string name)
    {
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    // Grouped by category with FM's own notation, which is far more compact than one object per attribute when a
    // whole squad comes back. A masked attribute is null.
    public static Dictionary<string, Dictionary<string, RatingResponse?>>? GroupAttributes(List<PlayerAttribute> attributes)
    {
        if (attributes.Count == 0)
        {
            return null;
        }

        return attributes
            .GroupBy(a => a.Category)
            .ToDictionary(
                group => group.Key.ToString().ToLowerInvariant(),
                group => group.ToDictionary(
                    a => a.Name,
                    a => a.IsKnown ? new RatingResponse { Min = a.Min!.Value, Max = a.Max!.Value } : null));
    }
}
