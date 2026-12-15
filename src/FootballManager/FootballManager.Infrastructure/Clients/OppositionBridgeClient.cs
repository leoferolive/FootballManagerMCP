using FootballManager.Application.Interfaces;
using FootballManager.Domain.Teams;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Teams;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Infrastructure.Clients;

// Reads a team's opposition report, as the game's team report screens do. The team is reached through the place
// TeamsBridgeClient knows (a list holding it), and the reads run as a read of another team, so the user's own is verified
// and put back as the game's current one after them.
internal sealed class OppositionBridgeClient(GameBridge bridge, TeamsBridgeClient teams) : IOppositionGameClient
{
    public async Task<OppositionReport> GetOppositionReportAsync(int teamId, CancellationToken cancellationToken = default)
    {
        var (root, path, name) = await RequireAsync(teamId, cancellationToken);

        return await OwnTeam.ReadOtherTeamAsync(bridge, () => ReadReportAsync(teamId, root, path, name, cancellationToken));
    }

    // The report and the injury list together, then each banned player's name through the ban.
    private async Task<OppositionReport> ReadReportAsync(int teamId, string root, string path, string name, CancellationToken cancellationToken)
    {
        var reportRead = bridge.GetRecordAsync<BridgeOppositionReportDto>(
            From(root).Base(path).Props(PreparationConstants.ReportPaths), cancellationToken);
        var injuredRead = bridge.GetListAsync<BridgeInjuredPlayerDto>(
            From(root).List($"{path}.{PreparationConstants.InjuryList}").Props(PreparationConstants.InjuredPaths),
            cancellationToken,
            gapsExpected: true);
        await Task.WhenAll(reportRead, injuredRead);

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
            Suspensions = bans.Select((ban, i) => OppositionReportMapping.Ban(ban, banned[i].Values)).ToList()
        };

        Warn(result, record.Pending, record.Errors?.Keys);
        return result;
    }

    // An empty list is only "nothing to report" when the game answered: an unanswered path is said, not read as empty.
    internal static void Warn(OppositionReport report, IEnumerable<string>? pending, IEnumerable<string>? rejected)
    {
        var unanswered = (pending ?? []).Concat(rejected ?? []).ToHashSet();

        foreach (var path in PreparationConstants.ReportPaths.Where(unanswered.Contains))
        {
            report.Warnings.Add($"The game left {path} unanswered, so what depends on it is missing, not empty; ask again in a moment.");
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
