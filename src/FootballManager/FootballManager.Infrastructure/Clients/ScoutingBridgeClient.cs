using FootballManager.Application.Interfaces;
using FootballManager.Domain.Players;
using FootballManager.Domain.Scouting;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// Reads the user's scouting through the MCPFM plugin: the scouting centre, the shortlist, the player search and the
// recruitment focuses with their players. Players are read with the user's manager and team as contexts, so the game
// answers with what the club's scouting knows of them, never more.
internal sealed class ScoutingBridgeClient(
    GameBridge bridge, GameVocabulary vocabulary, RemovedFocusLog removed, SearchPositions searchPositions) : IScoutingGameClient
{
    private const int SearchSteps = 10;
    private const int ScanPage = 100;
    private static readonly TimeSpan SearchStepPause = TimeSpan.FromMilliseconds(300);

    public async Task<ScoutingOverview> GetOverviewAsync(CancellationToken cancellationToken = default)
    {
        var counts = bridge.GetRecordAsync<BridgeScoutingCountsDto>(
            BridgeQuery.FromHuman()
                .WithHumanAndTeam()
                .Context(ScoutingConstants.PlayerRecruitment, true)
                .Props([
                    ScoutingConstants.CentreCounts, ScoutingConstants.ShortlistCount, ScoutingConstants.ScoutedPlayersCount,
                    ScoutingConstants.FocusListTypeFromHuman
                ]),
            cancellationToken);
        var scouts = bridge.GetListAsync<BridgeScoutDto>(
            BridgeQuery.FromHuman().List(ScoutingConstants.Scouts).WithHumanAndTeam().Props(ScoutingConstants.ScoutProperties),
            cancellationToken);
        var focuses = GetFocusesAsync(cancellationToken);
        var budget = GetBudgetAsync(cancellationToken);
        var shortlists = GetShortlistsAsync(cancellationToken);

        await Task.WhenAll(counts, scouts, focuses, budget, shortlists);

        var overview = (await counts).Values.Adapt<ScoutingOverview>();
        overview.Budget = await budget;
        overview.Scouts = (await scouts).Items.Select(scout => scout.Values.Adapt<Scout>()).ToList();
        overview.Focuses = await focuses;
        overview.Shortlists = await shortlists;
        return overview;
    }

    public async Task<List<Shortlist>> GetShortlistsAsync(CancellationToken cancellationToken = default)
    {
        var lists = await bridge.GetRecordAsync<BridgeShortlistsDto>(
            BridgeQuery.FromHuman()
                .WithHumanAndTeam()
                .Context(ScoutingConstants.PlayerRecruitment, true)
                .Props([ScoutingConstants.Shortlists, ScoutingConstants.SelectedShortlist]),
            cancellationToken);

        var selected = lists.Values.Selected?.Index;

        return (lists.Values.Shortlists ?? []).Select(list =>
        {
            var shortlist = list.Adapt<Shortlist>();
            shortlist.IsSelected = list.Index == selected;
            return shortlist;
        }).ToList();
    }

    public async Task<ScoutingBudget> GetBudgetAsync(CancellationToken cancellationToken = default)
    {
        var budget = await bridge.GetRecordAsync<BridgeScoutingBudgetDto>(
            BridgeQuery.FromHuman()
                .WithHumanAndTeam()
                .Props([ScoutingConstants.Budget, ScoutingConstants.CostsThisSeason, ScoutingConstants.CostsThisMonth]),
            cancellationToken);

        return budget.Values.Adapt<ScoutingBudget>();
    }

    public async Task<List<RecruitmentFocus>> GetFocusesAsync(CancellationToken cancellationToken = default)
    {
        var focuses = await bridge.GetListAsync<BridgeRecruitmentFocusDto>(
            BridgeQuery.FromHuman().List(ScoutingConstants.Focuses).WithHumanAndTeam().Props(ScoutingConstants.FocusProperties),
            cancellationToken);

        var mapped = focuses.Items.Select(focus => focus.Values.Adapt<RecruitmentFocus>()).ToList();
        removed.Flag(mapped);
        return mapped;
    }

    public async Task<ScoutedPlayerPage> GetPlayersAsync(
        ScoutingSource source,
        int? focusId,
        FocusPool pool,
        IReadOnlyCollection<AttributeDefinition> attributes,
        bool includeAbility,
        bool includeReport,
        int? take = null,
        ScoutedStatsRead? stats = null,
        IReadOnlyList<int>? positions = null,
        CancellationToken cancellationToken = default)
    {
        var query = List(source, focusId, pool).WithHumanAndTeam().Props(PlayerPaths(attributes, includeAbility, includeReport, stats));

        if (source == ScoutingSource.Search)
        {
            await FinishSearchAsync(cancellationToken);
        }

        var keys = vocabulary.KeysAsync(cancellationToken);
        var statusKeys = vocabulary.StatusKeysAsync(cancellationToken);
        var players = positions is null
            ? bridge.GetListAsync<BridgeScoutedPlayerDto>(
                take is { } count ? query.Take(count) : query,
                cancellationToken,
                gapsExpected: true)
            : ReadPositionsAsync(source, focusId, pool, PlayerPaths(attributes, includeAbility, includeReport, stats), positions, cancellationToken);
        var search = source == ScoutingSource.Search
            ? SearchStatusAsync(cancellationToken)
            : Task.FromResult<PlayerSearchStatus?>(null);

        await Task.WhenAll(keys, statusKeys, players, search);

        var list = await players;

        if (source == ScoutingSource.Search && positions is null)
        {
            // In the game's order: a player's place in the results, for acting on him next.
            searchPositions.Remember(list.Items.Select(player => player.Values.Id).ToList());
        }

        return new ScoutedPlayerPage
        {
            Players = list.Items
                .Select(player => player.Values)
                .ToList()
                .BuildAdapter()
                .AddParameters(MappingConfig.TacticKeysParameter, await keys)
                .AddParameters(MappingConfig.StatusKeysParameter, await statusKeys)
                .AddParameters(MappingConfig.StatGroupsParameter, stats?.Groups ?? [])
                .AddParameters(MappingConfig.StatUsageParameter, stats is not null)
                .AdaptToType<List<ScoutedPlayer>>(),
            Total = list.Total ?? list.Count,
            Search = await search
        };
    }

    public async Task<ScoutedSearchScan> ScanSearchAsync(
        IReadOnlyCollection<PlayerStatGroup> groups, int limit, CancellationToken cancellationToken = default)
    {
        await FinishSearchAsync(cancellationToken);

        var scan = new ScoutedSearchScan();
        var paths = new[] { GameConstants.UniqueId }.Concat(PlayerStatConstants.PathsFor(groups, withUsage: true)).ToList();

        while (scan.Rows.Count < limit)
        {
            var start = scan.Rows.Count;
            var page = await bridge.GetListAsync<BridgeScoutedPlayerDto>(
                List(ScoutingSource.Search, null, FocusPool.Recommended).WithHumanAndTeam().Skip(start).Take(Math.Min(ScanPage, limit - start)).Props(paths),
                cancellationToken,
                gapsExpected: true);

            scan.Total = page.Total ?? page.Count;

            if (page.Items.Count == 0)
            {
                break;
            }

            scan.Rows.AddRange(page.Items.Select((player, index) =>
                new ScoutedSearchRow(start + index, player.Values.Id ?? 0, PlayerStatGroupsMapper.Read(player.Values, groups, withUsage: true))));

            if (scan.Rows.Count >= scan.Total)
            {
                break;
            }
        }

        // The places the scan saw hold for acting on a player next, as for a page read from the start.
        searchPositions.Remember(scan.Rows.Select(row => (int?)row.Id).ToList());
        return scan;
    }

    // Only the players at these places of the list: each run of neighbours in one read, the answer's total the whole list's.
    private async Task<BridgeListDto<BridgeScoutedPlayerDto>> ReadPositionsAsync(
        ScoutingSource source, int? focusId, FocusPool pool, List<string> paths, IReadOnlyList<int> positions, CancellationToken cancellationToken)
    {
        var runs = new List<(int Start, int Count)>();

        foreach (var position in positions.Order())
        {
            if (runs.Count > 0 && runs[^1].Start + runs[^1].Count == position)
            {
                runs[^1] = (runs[^1].Start, runs[^1].Count + 1);
            }
            else
            {
                runs.Add((position, 1));
            }
        }

        BridgeListDto<BridgeScoutedPlayerDto>? read = null;

        foreach (var (start, count) in runs.Count > 0 ? runs : [(0, 0)])
        {
            var part = await bridge.GetListAsync<BridgeScoutedPlayerDto>(
                List(source, focusId, pool).WithHumanAndTeam().Props(paths).Skip(start).Take(count),
                cancellationToken,
                gapsExpected: true);

            if (read is null)
            {
                read = part;
            }
            else
            {
                read.Items.AddRange(part.Items);
            }
        }

        return read!;
    }

    // The game runs a search in steps, as its screen reads the results: each read of the list takes it further. Reading
    // its size (no players) until that holds steady lets a search left half run (after a load) finish first.
    private async Task FinishSearchAsync(CancellationToken cancellationToken)
    {
        var size = InSearch(BridgeQuery.FromHuman(), ScoutingConstants.PlayerSearch)
            .List(ScoutingConstants.PersonSearch)
            .WithHumanAndTeam()
            .Take(0)
            .Props([GameConstants.UniqueId]);
        int? previous = null;

        for (var read = 0; read < SearchSteps; read++)
        {
            var total = (await bridge.GetListAsync<BridgeScoutedPlayerDto>(size, cancellationToken, gapsExpected: true)).Total;

            if (total == previous)
            {
                return;
            }

            previous = total;
            await Task.Delay(SearchStepPause, cancellationToken);
        }
    }

    private async Task<PlayerSearchStatus?> SearchStatusAsync(CancellationToken cancellationToken)
    {
        var status = await bridge.GetRecordAsync<BridgeSearchStatusDto>(
            InSearch(BridgeQuery.FromHuman(), ScoutingConstants.PlayerSearch)
                .WithHumanAndTeam()
                .Props([ScoutingConstants.SearchStatus, ScoutingConstants.SearchInterest, ScoutingConstants.SearchAttributes]),
            cancellationToken);

        return status.Values.Adapt<PlayerSearchStatus>();
    }

    private static BridgeQuery List(ScoutingSource source, int? focusId, FocusPool pool)
    {
        return source switch
        {
            ScoutingSource.Shortlist => InSearch(BridgeQuery.FromHuman(), ScoutingConstants.ShortlistSearch)
                .List(ScoutingConstants.PersonSearch),
            ScoutingSource.Search => InSearch(BridgeQuery.FromHuman(), ScoutingConstants.PlayerSearch)
                .List(ScoutingConstants.PersonSearch),
            ScoutingSource.Focus => BridgeQuery.FromHuman().List(ScoutingConstants.FocusPlayers(
                focusId ?? throw new ArgumentNullException(nameof(focusId), "A focus's players need the focus's id."), pool)),
            _ => BridgeQuery.FromHuman().List(ScoutingConstants.Recommendations)
        };
    }

    /// <summary>
    /// The person search holding the shortlist (type 0) or the player search (type 1): the type goes along wherever a
    /// path goes through it.
    /// </summary>
    public static BridgeQuery InSearch(BridgeQuery query, int? searchType)
    {
        return searchType is { } type ? query.Context(ScoutingConstants.SearchType, type) : query;
    }

    private static List<string> PlayerPaths(
        IReadOnlyCollection<AttributeDefinition> attributes, bool includeAbility, bool includeReport, ScoutedStatsRead? stats)
    {
        var paths = new List<string>(ScoutingConstants.PlayerBasics);

        if (stats is not null)
        {
            paths.AddRange(PlayerStatConstants.PathsFor(stats.Groups, withUsage: true));
        }

        foreach (var attribute in attributes)
        {
            paths.Add(GameConstants.AttributeMin(attribute));
            paths.Add(GameConstants.AttributeMax(attribute));
        }

        if (includeAbility)
        {
            paths.Add(GameConstants.CurrentAbility);
            paths.Add(GameConstants.PotentialAbility);
        }

        if (includeReport)
        {
            paths.AddRange(ScoutingConstants.PlayerReport);
        }

        return paths;
    }
}
