using FootballManager.Application.Interfaces;
using FootballManager.Domain.Teams;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Teams;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Infrastructure.Clients;

// Reads a team's opposition report, as the game's team report screens do. The team is reached through the place
// TeamsBridgeClient knows (a list holding it), and the reads run as a read of another team, so the user's own is verified
// and put back as the game's current one after them.
internal sealed class OppositionBridgeClient(GameBridge bridge, GameVocabulary vocabulary, TeamsBridgeClient teams) : IOppositionGameClient
{
    public async Task<OppositionReport> GetOppositionReportAsync(
        int teamId, OppositionSections sections = OppositionSections.None, CancellationToken cancellationToken = default)
    {
        var (root, path, name) = await RequireAsync(teamId, cancellationToken);

        return await OwnTeam.ReadOtherTeamAsync(bridge, () => ReadReportAsync(teamId, root, path, name, sections, cancellationToken));
    }

    // The report and the injury list together, then each banned player's name through the ban.
    private async Task<OppositionReport> ReadReportAsync(
        int teamId, string root, string path, string name, OppositionSections sections, CancellationToken cancellationToken)
    {
        var reportRead = bridge.GetRecordAsync<BridgeOppositionReportDto>(
            From(root).Base(path).Props(PreparationConstants.ReportPaths), cancellationToken);
        var injuredRead = bridge.GetListAsync<BridgeInjuredPlayerDto>(
            From(root).List($"{path}.{PreparationConstants.InjuryList}").Props(PreparationConstants.InjuredPaths),
            cancellationToken,
            gapsExpected: true);

        // Each section collects its own warnings (they run side by side), merged below in a fixed order.
        List<string> lineupWarnings = [], tacticsWarnings = [], formationsWarnings = [], goalsWarnings = [];
        var lineupRead = sections.HasFlag(OppositionSections.ExpectedLineup) ? ReadLineupAsync(root, path, lineupWarnings, cancellationToken) : null;
        var tacticsRead = sections.HasFlag(OppositionSections.Tactics) ? ReadTacticsAsync(root, path, tacticsWarnings, cancellationToken) : null;
        var formationsRead = sections.HasFlag(OppositionSections.Formations) ? ReadFormationsAsync(root, path, formationsWarnings, cancellationToken) : null;
        var goalsRead = sections.HasFlag(OppositionSections.GoalAnalysis) ? ReadGoalAnalysisAsync(root, path, goalsWarnings, cancellationToken) : null;
        await Task.WhenAll(new Task?[] { reportRead, injuredRead, lineupRead, tacticsRead, formationsRead, goalsRead }.OfType<Task>());

        var record = await reportRead;
        var report = record.Values;
        var bans = report.Bans ?? [];
        var banned = await Task.WhenAll(bans.Select((_, i) => bridge.GetRecordAsync<BridgeReportPlayerDto>(
            From(root).Base($"{TeamConstants.Item($"{path}.{PreparationConstants.Bans}", i)}.{PreparationConstants.BannedPlayer}")
                .Props([GameConstants.UniqueId, GameConstants.Name]),
            cancellationToken)));

        var result = new OppositionReport
        {
            TeamId = teamId,
            TeamName = name,
            Scout = report.Scout,
            Assessment = report.Assessment,
            KeyPlayer = report.KeyPlayerName is null ? null : new ReportPlayer { PlayerId = report.KeyPlayerId, Name = report.KeyPlayerName },
            Strengths = OppositionReportMapping.Notes(report.Strengths),
            Weaknesses = OppositionReportMapping.Notes(report.Weaknesses),
            Injuries = (await injuredRead).Items.Select(item => OppositionReportMapping.Injured(item.Values)).ToList(),
            ReturnsNote = report.ReturnsNote,
            Suspensions = bans.Select((ban, i) => OppositionReportMapping.Ban(ban, banned[i].Values)).ToList(),
            ExpectedLineup = lineupRead is null ? null : await lineupRead,
            ExpectedTactics = tacticsRead is null ? null : await tacticsRead,
            Formations = formationsRead is null ? null : await formationsRead,
            GoalAnalysis = goalsRead is null ? null : await goalsRead
        };

        Warn(result, record.Pending, record.Errors?.Keys);

        // Names of suspended players and fields of injured ones the game left unanswered are missing, not blank.
        foreach (var (ban, i) in banned.Select((ban, i) => (ban, i)))
        {
            UnansweredReads.Warn(result.Warnings, $"the name of suspended player {i + 1}", ban);
        }

        foreach (var item in (await injuredRead).Items)
        {
            UnansweredReads.Warn(result.Warnings, $"part of the injury of {item.Values.Name ?? "a player"}", UnansweredReads.Paths(item));
        }

        result.Warnings.AddRange(lineupWarnings);
        result.Warnings.AddRange(tacticsWarnings);
        result.Warnings.AddRange(formationsWarnings);
        result.Warnings.AddRange(goalsWarnings);
        return result;
    }

    // The report gives the same players in the same positions for both phases; only the roles differ. Roles and duties are the
    // game's enum names, from the role masks (never its display text).
    private async Task<ExpectedLineup> ReadLineupAsync(string root, string path, List<string> warnings, CancellationToken cancellationToken)
    {
        var keys = vocabulary.KeysAsync(cancellationToken);
        var withBallRead = ExpectedTacticAsync(root, path, inPossession: true, cancellationToken);
        var withoutBallRead = ExpectedTacticAsync(root, path, inPossession: false, cancellationToken);
        await Task.WhenAll(keys, withBallRead, withoutBallRead);

        var withBall = (await withBallRead).Values;
        var withoutBall = (await withoutBallRead).Values;
        UnansweredReads.Warn(warnings, "section expectedLineup", await withBallRead);
        UnansweredReads.Warn(warnings, "section expectedLineup (out of possession)", await withoutBallRead);

        var slots = withBall.Tactic?.Players ?? [];
        var outOfPossession = (withoutBall.Tactic?.Players ?? [])
            .Where(slot => slot.Player?.Index is not null)
            .GroupBy(slot => slot.Player!.Index!.Value)
            .ToDictionary(group => group.Key, group => group.First());

        var players = await Task.WhenAll(slots.Select((_, i) => bridge.GetRecordAsync<BridgeExpectedPlayerDto>(
            From(root).Base($"{TeamConstants.Item($"{path}.{PreparationConstants.ExpectedPlayers}", i)}.{PreparationConstants.ExpectedPlayer}")
                .RefOn(PreparationConstants.TeamRequestingReport, GameConstants.HumanRoot, TeamConstants.OwnTeam)
                .Context(TacticConstants.InPossession, true)
                .Props([GameConstants.UniqueId, GameConstants.Name]),
            cancellationToken)));

        foreach (var player in players)
        {
            UnansweredReads.Warn(warnings, "a player of section expectedLineup", player);
        }

        var tacticKeys = await keys;

        return new ExpectedLineup
        {
            Formation = withBall.Tactic?.FormationType,
            Summary = withBall.Tactic?.TacticSummaryString,
            Players = slots.Select((slot, i) =>
            {
                var (role, duty) = Decode(slot.Role, tacticKeys, inPossession: true);
                var other = slot.Player?.Index is { } index ? outOfPossession.GetValueOrDefault(index) : null;
                var (otherRole, otherDuty) = Decode(other?.Role, tacticKeys, inPossession: false);

                return new ExpectedPlayer
                {
                    PlayerId = players[i].Values.Id,
                    Name = players[i].Values.Name,
                    Position = slot.Position is { } mask ? PositionMasks.ToPosition(mask)?.Code : null,
                    Role = role,
                    Duty = duty,
                    OutOfPossessionRole = otherRole,
                    OutOfPossessionDuty = otherDuty
                };
            }).ToList()
        };
    }

    // The expected line-up with the roles of one phase, as the user's team's report asks for it.
    private Task<BridgeRecordDto<BridgeExpectedTacticValuesDto>> ExpectedTacticAsync(
        string root, string path, bool inPossession, CancellationToken cancellationToken)
    {
        return bridge.GetRecordAsync<BridgeExpectedTacticValuesDto>(
            From(root).Base(path)
                .RefOn(PreparationConstants.TeamRequestingReport, GameConstants.HumanRoot, TeamConstants.OwnTeam)
                .Context(TacticConstants.InPossession, inPossession)
                .Props([PreparationConstants.ExpectedTactic]),
            cancellationToken);
    }

    private static (string? Role, string? Duty) Decode(ulong? mask, TacticKeys keys, bool inPossession)
    {
        return mask is { } value ? ExpectedRoles.Decode(value, keys.Roles(inPossession), keys.Duties(inPossession)) : (null, null);
    }

    // The expected style with its preset instructions (ids the game names through /names, as keys), and the manager's profile.
    private async Task<ExpectedTactics> ReadTacticsAsync(string root, string path, List<string> warnings, CancellationToken cancellationToken)
    {
        var styleRead = bridge.GetRecordAsync<BridgeTacticalStyleValuesDto>(
            From(root).Base(path)
                .RefOn(PreparationConstants.TeamRequestingReport, GameConstants.HumanRoot, TeamConstants.OwnTeam)
                .Props([PreparationConstants.TacticalStyle]),
            cancellationToken);
        var managerRead = bridge.GetRecordAsync<BridgeManagerDto>(
            From(root).Base($"{path}.{PreparationConstants.Manager}").Props(PreparationConstants.ManagerPaths), cancellationToken);
        await Task.WhenAll(styleRead, managerRead);

        UnansweredReads.Warn(warnings, "section tactics (style)", await styleRead);
        UnansweredReads.Warn(warnings, "section tactics (manager)", await managerRead);
        var style = (await styleRead).Values.Style;
        var ids = (style?.InPossessionInstructionList ?? []).Concat(style?.OutOfPossessionInstructionList ?? []);
        var names = await bridge.GetNamesAsync(ids.Where(id => id > 0).Select(id => (ulong)id), cancellationToken);

        return new ExpectedTactics
        {
            Style = style?.TacticalStyleName,
            StyleDescription = style?.TacticalStyleString,
            InPossessionInstructions = ExpectedTacticsMapping.Instructions(style?.InPossessionInstructionList, names),
            OutOfPossessionInstructions = ExpectedTacticsMapping.Instructions(style?.OutOfPossessionInstructionList, names),
            Manager = ExpectedTacticsMapping.Manager((await managerRead).Values)
        };
    }

    private async Task<FormationAnalysis> ReadFormationsAsync(string root, string path, List<string> warnings, CancellationToken cancellationToken)
    {
        var record = await bridge.GetRecordAsync<BridgeFormationAnalysisDto>(
            From(root).Base(path).Props([PreparationConstants.ExpectedFormations]), cancellationToken);

        UnansweredReads.Warn(warnings, "section formations", record);

        return new FormationAnalysis
        {
            Used = FormationAnalysisMapping.Phases(record.Values.Formations?.FormationsUsed),
            Faced = FormationAnalysisMapping.Phases(record.Values.Formations?.FormationsFaced)
        };
    }

    // The goal analysis and the set-piece findings of the team report (the latter worded about the team, not "we").
    private async Task<GoalAnalysis> ReadGoalAnalysisAsync(string root, string path, List<string> warnings, CancellationToken cancellationToken)
    {
        var goalsRead = bridge.GetRecordAsync<BridgeGoalAnalysisDto>(
            From(root).Base(path).Props([
                PreparationConstants.GoalsScored, PreparationConstants.GoalsConceded, PreparationConstants.AssistsScored,
                PreparationConstants.AssistsConceded, PreparationConstants.ScorerPositions, PreparationConstants.ConcederPositions
            ]),
            cancellationToken);
        var setPiecesRead = bridge.GetRecordAsync<BridgeSetPieceAnalysisDto>(
            From(root).Base(path).WithHumanAndTeam().Context(PreparationConstants.SetPieceAboutUs, false)
                .Props([PreparationConstants.SetPieceAnalysis]),
            cancellationToken);
        await Task.WhenAll(goalsRead, setPiecesRead);

        var goals = (await goalsRead).Values;
        var goalsAnswered = !UnansweredReads.Warn(warnings, "section goalAnalysis", await goalsRead);
        UnansweredReads.Warn(warnings, "the set-piece notes of section goalAnalysis", await setPiecesRead);
        var placeholders = GoalAnalysisMapping.Placeholders(
            goals.GoalsScored?.SummaryStrings, goals.AssistsScored?.SummaryStrings,
            goals.GoalsConceded?.SummaryStrings, goals.AssistsConceded?.SummaryStrings);

        return new GoalAnalysis
        {
            Scoring = GoalAnalysisMapping.Pattern(goals.GoalsScored, goals.AssistsScored, goals.ScorerPositions, placeholders, answered: goalsAnswered),
            Conceding = GoalAnalysisMapping.Pattern(goals.GoalsConceded, goals.AssistsConceded, goals.ConcederPositions, placeholders, answered: goalsAnswered),
            SetPieces = GoalAnalysisMapping.SetPieces((await setPiecesRead).Values.Graphs)
        };
    }

    // An empty list is only "nothing to report" when the game answered: an unanswered path is said, not read as empty.
    internal static void Warn(OppositionReport report, IEnumerable<string>? pending, IEnumerable<string>? rejected)
    {
        var unanswered = (pending ?? []).Concat(rejected ?? []).ToHashSet();

        // The report's scout (TeamReportProvider.Name) is never answered, even for a team of the user's own league, so it says nothing
        // about the game being busy: it stays null without a warning to ask again.
        foreach (var path in PreparationConstants.ReportPaths.Where(path => path != PreparationConstants.ReportScout && unanswered.Contains(path)))
        {
            report.Warnings.Add($"The game left {path} unanswered, so what depends on it is missing, not empty; ask again in a moment.");
        }

        if (unanswered.Contains(PreparationConstants.ReportScout))
        {
            report.Warnings.Add($"The game left {PreparationConstants.ReportScout} unanswered, so the report's scout is unknown (it may have "
                                + "one); it is never answered in FM27 27.2.0, so asking again won't help.");
        }

        if (!unanswered.Contains(PreparationConstants.Strengths) && !unanswered.Contains(PreparationConstants.Weaknesses)
            && report.Strengths.Count == 0 && report.Weaknesses.Count == 0)
        {
            report.Warnings.Add("The report lists no strengths or weaknesses: the user's scouts have probably not reported on this team yet "
                                + "(scout_team assigns one); the injuries, suspensions and assessment don't depend on it.");
        }
    }

    private async Task<(string Root, string Path, string Name)> RequireAsync(int teamId, CancellationToken cancellationToken)
    {
        return await teams.LocateAsync(teamId, cancellationToken)
            ?? throw new ArgumentException($"Team {teamId} isn't in the user's league or competitions.", nameof(teamId));
    }

    private static BridgeQuery From(string root)
    {
        return root == GameConstants.GameRoot ? BridgeQuery.FromGame() : BridgeQuery.FromHuman();
    }
}
