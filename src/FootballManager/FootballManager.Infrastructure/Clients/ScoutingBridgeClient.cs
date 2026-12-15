using System.Globalization;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Players;
using FootballManager.Domain.Scouting;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Mappings;
using Mapster;
using Microsoft.Extensions.Logging;

namespace FootballManager.Infrastructure.Clients;

// Reads the user's scouting through the MCPFM plugin: the scouting centre, the shortlist, the player search and the
// recruitment focuses with their players. Players are read with the user's manager and team as contexts, so the game
// answers with what the club's scouting knows of them, never more.
internal sealed class ScoutingBridgeClient(
    GameBridge bridge,
    GameVocabulary vocabulary,
    RemovedFocusLog removed,
    SearchPositions searchPositions,
    ILogger<ScoutingBridgeClient> logger) : IScoutingGameClient
{
    private const int SearchSteps = 10;
    private const int ScanPage = 100;

    // Places this close are read as one run: the few players between cost less than another read.
    private const int RunGap = 5;

    // Players out of place looked for by id, at most: past these the search has moved too much to chase each one.
    private const int MaxIdLookups = 10;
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

        // A list always has a name (the default one has the game's label): a blank one is the game answering while it
        // processes. One with a place is named by it; the lists have no warnings channel, so what was missing is logged.
        var identity = await ListIdentity.RequireRowsAsync(
            bridge, lists.Values.Shortlists ?? [], "shortlists", tolerateSome: true,
            list => string.IsNullOrWhiteSpace(list.DisplayString),
            list =>
            {
                if (list.Index is not { } index)
                {
                    return null;
                }

                list.DisplayString = $"shortlist {index}";
                return index.ToString(CultureInfo.InvariantCulture);
            },
            cancellationToken);

        ListIdentity.Log(bridge, identity, "shortlist", by: "place");

        return identity.Kept.Select(list =>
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

        var identity = await ListIdentity.RequireNamedAsync(
            bridge, focuses.Items, "recruitment focuses", tolerateSome: true, GameConstants.Name,
            focus => focus.Name, (focus, name) => focus.Name = name, focus => focus.Id, "focus", cancellationToken);

        ListIdentity.Log(bridge, identity, "focus");

        var mapped = identity.Kept.Select(focus => focus.Values.Adapt<RecruitmentFocus>()).ToList();
        removed.Flag(mapped, bridge.TargetName);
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
        IReadOnlyList<ScoutedPlace>? places = null,
        CancellationToken cancellationToken = default)
    {
        var query = List(source, focusId, pool).WithHumanAndTeam().Props(PlayerPaths(attributes, includeAbility, includeReport, stats));

        // A read by place follows a scan, which has seen the search finish.
        if (source == ScoutingSource.Search && places is null)
        {
            await FinishSearchAsync(cancellationToken);
        }

        var keys = vocabulary.KeysAsync(cancellationToken);
        var statusKeys = vocabulary.StatusKeysAsync(cancellationToken);
        var players = places is null
            ? WholeAsync(take is { } count ? query.Take(count) : query, cancellationToken)
            : ReadPlacesAsync(source, focusId, pool, PlayerPaths(attributes, includeAbility, includeReport, stats), places, cancellationToken);
        var search = source == ScoutingSource.Search
            ? SearchStatusAsync(cancellationToken)
            : Task.FromResult<PlayerSearchStatus?>(null);

        await Task.WhenAll(keys, statusKeys, players, search);

        var (list, moved) = await players;

        // A row the game left without a name is the game answering while it processes. The list itself stays as read (the
        // search's places are by position); the page holds the rows to go on with.
        var identity = await ListIdentity.RequireNamedAsync(
            bridge, list.Items, "scouted players", tolerateSome: true, GameConstants.Name,
            player => player.Name, (player, name) => player.Name = name, player => player.Id, "player", cancellationToken);
        var warnings = ListIdentity.Warnings(identity, "player");

        if (source == ScoutingSource.Search && places is null)
        {
            // In the game's order: a player's place in the results, for acting on him next.
            searchPositions.Remember(list.Items.Select(player => player.Values.Id).ToList());
        }

        var mapped = identity.Kept
            .Select(player => player.Values)
            .ToList()
            .BuildAdapter()
            .AddParameters(MappingConfig.TacticKeysParameter, await keys)
            .AddParameters(MappingConfig.StatusKeysParameter, await statusKeys)
            .AddParameters(MappingConfig.StatGroupsParameter, stats?.Groups ?? [])
            .AddParameters(MappingConfig.StatUsageParameter, stats is not null)
            .AdaptToType<List<ScoutedPlayer>>();

        if (stats?.WithContract == true)
        {
            // A contract value the game left pending or rejected stays null: unknown, not zero.
            for (var index = 0; index < mapped.Count; index++)
            {
                var row = identity.Kept[index];
                var unanswered = (row.Pending ?? []).Concat((IEnumerable<string>?)row.Errors?.Keys ?? []).ToList();
                mapped[index].Contract = row.Values.Adapt<PlayerContract>();
                mapped[index].ClubWageUnanswered = unanswered.Contains(ContractConstants.Wage);
            }
        }

        return new ScoutedPlayerPage
        {
            Moved = moved,
            Warnings = warnings.Count > 0 ? warnings : null,
            Players = mapped,
            Total = list.Total ?? list.Count,
            Search = await search
        };
    }

    public async Task<ScoutedSearchScan> ScanSearchAsync(
        IReadOnlyCollection<PlayerStatGroup> groups, int limit, bool withGrade = false, CancellationToken cancellationToken = default)
    {
        await FinishSearchAsync(cancellationToken);

        var scan = new ScoutedSearchScan();
        var paths = new[] { GameConstants.UniqueId }.Concat(PlayerStatConstants.PathsFor(groups, withUsage: true)).ToList();

        if (withGrade)
        {
            paths.Add(ScoutingConstants.Grade);
        }

        while (scan.Rows.Count < limit)
        {
            var start = scan.Rows.Count;
            var page = await bridge.GetListAsync<BridgeScoutedPlayerDto>(
                List(ScoutingSource.Search, null, FocusPool.Recommended).WithHumanAndTeam().Skip(start).Take(Math.Min(ScanPage, limit - start)).Props(paths),
                cancellationToken,
                gapsExpected: true);

            scan.Total = page.Total ?? page.Count;

            // The scan reads stats, not names: a row without an id is one the game left empty. Rows are reached by place,
            // so none is dropped here; the read fails when the game is busy or most of the page is empty.
            var identity = await ListIdentity.RequireRowsAsync(
                bridge, page.Items, "ranked players", tolerateSome: true,
                player => player.Values.Id is null || player.Pending?.Contains(GameConstants.UniqueId) == true,
                _ => null, cancellationToken, missing: "an id");

            ListIdentity.Log(bridge, identity, "ranked player", "an id");

            if (page.Items.Count == 0)
            {
                break;
            }

            scan.Rows.AddRange(page.Items.Select((player, index) =>
                new ScoutedSearchRow(
                    start + index, player.Values.Id ?? 0, PlayerStatGroupsMapper.Read(player.Values, groups, withUsage: true), player.Values.Grade)));

            if (scan.Rows.Count >= scan.Total)
            {
                break;
            }
        }

        // The places the scan saw hold for acting on a player next, as for a page read from the start.
        searchPositions.Remember(scan.Rows.Select(row => (int?)row.Id).ToList());
        return scan;
    }

    private async Task<(BridgeListDto<BridgeScoutedPlayerDto> List, int Moved)> WholeAsync(BridgeQuery query, CancellationToken cancellationToken)
    {
        return (await bridge.GetListAsync<BridgeScoutedPlayerDto>(query, cancellationToken, gapsExpected: true), 0);
    }

    // The players expected at these places of the list. Places a few apart are read as one run (the players between
    // are read and dropped), which costs less than a read each. A player no longer at his place (the search moved
    // since the ranking saw it) is looked for by his id, up to MaxIdLookups of them; one who can't be found, or past
    // that many, is counted as moved.
    private async Task<(BridgeListDto<BridgeScoutedPlayerDto> List, int Moved)> ReadPlacesAsync(
        ScoutingSource source, int? focusId, FocusPool pool, List<string> paths, IReadOnlyList<ScoutedPlace> places, CancellationToken cancellationToken)
    {
        var runs = new List<(int Start, int End)>();

        foreach (var place in places.OrderBy(place => place.Position))
        {
            if (runs.Count > 0 && place.Position - runs[^1].End <= RunGap + 1)
            {
                runs[^1] = (runs[^1].Start, place.Position);
            }
            else
            {
                runs.Add((place.Position, place.Position));
            }
        }

        var read = new BridgeListDto<BridgeScoutedPlayerDto>();
        var at = new Dictionary<int, BridgeRecordDto<BridgeScoutedPlayerDto>>();

        foreach (var (start, end) in runs.Count > 0 ? runs : [(0, -1)])
        {
            var part = await bridge.GetListAsync<BridgeScoutedPlayerDto>(
                List(source, focusId, pool).WithHumanAndTeam().Props(paths).Skip(start).Take(end - start + 1),
                cancellationToken,
                gapsExpected: true);

            read.Total = part.Total ?? part.Count;

            // Rows are matched by id: one the game sent empty would count as moved, so the game is asked first. Only the
            // rows at the places asked for count (the ones between are read and dropped); the run is kept whole.
            var wanted = places.Select(place => place.Position).ToHashSet();
            var used = part.Items.Where((_, i) => wanted.Contains(start + i)).ToList();
            // Only the check (busy, or most rows empty) is made here: the rows are left as read, so GetPlayersAsync finds
            // the missing names too and gives the caller the warning.
            await ListIdentity.RequireRowsAsync(
                bridge, used, "scouted players", tolerateSome: true,
                player => ListIdentity.Missing(player, player.Values.Name, GameConstants.Name),
                player => player.Values.Id?.ToString(CultureInfo.InvariantCulture), cancellationToken);

            for (var i = 0; i < part.Items.Count; i++)
            {
                at[start + i] = part.Items[i];
            }
        }

        var moved = 0;
        var lookups = 0;

        foreach (var place in places.OrderBy(place => place.Position))
        {
            if (at.TryGetValue(place.Position, out var item) && item.Values.Id == place.Id)
            {
                read.Items.Add(item);
            }
            else if (source == ScoutingSource.Search && lookups++ < MaxIdLookups
                     && await FindByIdAsync(paths, place.Id, cancellationToken) is { } found)
            {
                read.Items.Add(found);
            }
            else
            {
                moved++;
            }
        }

        read.Count = read.Items.Count;
        return (read, moved);
    }

    // The player of this id in the search, through the list's selector by id; null when it no longer holds him.
    private async Task<BridgeRecordDto<BridgeScoutedPlayerDto>?> FindByIdAsync(List<string> paths, int id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await bridge.GetRecordAsync<BridgeScoutedPlayerDto>(
                InSearch(BridgeQuery.FromHuman(), ScoutingConstants.PlayerSearch)
                    .Base($"{ScoutingConstants.PersonSearch}[{GameConstants.UniqueId}={id.ToString(CultureInfo.InvariantCulture)}]")
                    .WithHumanAndTeam()
                    .Props(paths),
                cancellationToken);

            return found.Values.Id == id ? found : null;
        }
        catch (GameUnavailableException exception)
        {
            // An error answer means the selector found nobody; no answer at all (a timeout) is the game, not the search.
            if (exception.InnerException is TaskCanceledException or HttpRequestException)
            {
                logger.LogWarning(
                    exception, "Player {PlayerId} counted as moved in the search: the game didn't answer the read by id.", id);
            }

            return null;
        }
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

            if (stats.WithContract)
            {
                paths.AddRange(ContractConstants.CostProperties);
            }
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
