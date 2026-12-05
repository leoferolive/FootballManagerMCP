using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Players;
using FootballManager.Domain.Scouting;

namespace FootballManager.Application.Services;

public interface IScoutingService
{
    /// <summary>The scouting centre's counts, the club's scouts and its recruitment focuses.</summary>
    Task<Result<ScoutingOverview>> GetOverviewAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The players of one of the user's scouting lists, as the club's scouting knows them, best graded first. A focus
    /// is named by its id (from the overview). The player search holds hundreds of players or more: only its first
    /// <paramref name="limit"/> are read (<see cref="ScoutingService.DefaultSearchLimit"/> by default), in the search screen's order.
    /// <paramref name="statGroups"/> adds each player's season numbers (usage and these groups, per 90). A
    /// <paramref name="minMinutes"/> cut-off drops whoever has played less (or has no minutes), and
    /// <paramref name="sortBy"/> (a key of <see cref="PlayerStatKeys"/>) orders the players by that stat, best first,
    /// those without it last; the search is then ranked over its first <see cref="ScoutingService.SearchScanLimit"/>
    /// results rather than its first <paramref name="limit"/>, and the best <paramref name="limit"/> are read in full.
    /// </summary>
    Task<Result<ScoutedPlayerList>> GetPlayersAsync(
        ScoutingSource source = ScoutingSource.Recommendations,
        int? focusId = null,
        FocusPool pool = FocusPool.Recommended,
        bool includeAttributes = false,
        bool includeHidden = false,
        bool includeReport = false,
        int? limit = null,
        IReadOnlyCollection<string>? statGroups = null,
        int? minMinutes = null,
        string? sortBy = null,
        CancellationToken cancellationToken = default);
}

public class ScoutingService(IScoutingGameClient gameClient, IPlayerSearchGameClient searchClient) : IScoutingService
{
    public const int DefaultSearchLimit = 50;
    public const int MaxLimit = 200;

    /// <summary>The most results of the search a ranking (a minutes cut-off or a sort) reads; the rest stay unranked.</summary>
    public const int SearchScanLimit = 1000;

    public const int MaxMinutes = 10000;

    public async Task<Result<ScoutingOverview>> GetOverviewAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return Result.Ok(await gameClient.GetOverviewAsync(cancellationToken));
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<ScoutingOverview>(new GameUnavailableError(exception.Message));
        }
    }

    public async Task<Result<ScoutedPlayerList>> GetPlayersAsync(
        ScoutingSource source = ScoutingSource.Recommendations,
        int? focusId = null,
        FocusPool pool = FocusPool.Recommended,
        bool includeAttributes = false,
        bool includeHidden = false,
        bool includeReport = false,
        int? limit = null,
        IReadOnlyCollection<string>? statGroups = null,
        int? minMinutes = null,
        string? sortBy = null,
        CancellationToken cancellationToken = default)
    {
        if (source == ScoutingSource.Focus && focusId is null)
        {
            return Fail("focusId", "A focus's players need the focus's id (get_scouting lists the focuses).");
        }

        if (source != ScoutingSource.Focus && focusId is not null)
        {
            return Fail("focusId", "A focus id only goes with the focus source.");
        }

        if (limit is < 1 or > MaxLimit)
        {
            return Fail("limit", $"The limit runs 1 to {MaxLimit}.");
        }

        if (minMinutes is < 0 or > MaxMinutes)
        {
            return Fail("minMinutes", $"The minutes cut-off runs 0 to {MaxMinutes}.");
        }

        var groups = StatGroupNames.Parse(statGroups);

        if (groups.IsFailed)
        {
            return groups.ToResult<ScoutedPlayerList>();
        }

        PlayerStatKey? sortKey = null;

        if (!string.IsNullOrWhiteSpace(sortBy))
        {
            sortKey = PlayerStatKeys.Resolve(sortBy);

            if (sortKey is null)
            {
                return Fail("sortBy", $"'{sortBy}' isn't a stat to sort by. Use a group and stat like 'pressing.pressuresAttemptedPer90' " +
                                      $"(or the stat alone, as its name is unique), any of: {string.Join(", ", PlayerStatKeys.AllKeys())}.");
            }
        }

        // The group a sort reads comes back too, so the answer shows the number it was ordered by.
        var readGroups = groups.Value.ToList();

        if (sortKey?.Group is { } sortGroup && !readGroups.Contains(sortGroup))
        {
            readGroups.Add(sortGroup);
        }

        var ranked = minMinutes is not null || sortKey is not null;
        var stats = ranked || readGroups.Count > 0 ? new ScoutedStatsRead(readGroups) : null;

        // Hidden values are never fetched unless asked for, so they can't leak into an answer by accident.
        var attributes = new List<AttributeDefinition>();

        if (includeAttributes)
        {
            attributes.AddRange(PlayerAttributes.Visible);
        }

        if (includeHidden)
        {
            attributes.AddRange(PlayerAttributes.Hidden);
        }

        try
        {
            RecruitmentFocus? focus = null;

            if (focusId is { } id)
            {
                var focuses = await gameClient.GetFocusesAsync(cancellationToken);
                focus = focuses.FirstOrDefault(f => f.Id == id);

                if (focus is null)
                {
                    var known = string.Join(", ", focuses.Select(f => $"{f.Name} (id {f.Id})"));
                    return Fail("focusId", $"No recruitment focus with id {id}. The club's focuses: {(known.Length > 0 ? known : "none")}.");
                }

                if (focus.ShowsRemovedFocus)
                {
                    return Fail("focusId", $"The game still shows the removed focus '{focus.Name}' under id {id}, which it has " +
                                           "given a newer focus: its players would be the removed focus's. They can be read " +
                                           "once the game refreshes its focus list.");
                }
            }

            var scan = source == ScoutingSource.Search && ranked;
            var scanned = (int?)null;
            IReadOnlyList<int>? positions = null;
            int? total = null;
            int? matching = null;

            if (scan)
            {
                // Rank the search's results on their numbers alone, then read the best in full.
                var found = await gameClient.ScanSearchAsync(readGroups, SearchScanLimit, cancellationToken);
                var ranking = Rank(found.Rows, row => row.Detail, minMinutes, sortKey).ToList();
                var best = ranking.Take(limit ?? DefaultSearchLimit).ToList();
                scanned = found.Rows.Count;
                matching = minMinutes is null ? null : ranking.Count;
                total = found.Total;
                positions = best.Select(row => row.Position).Order().ToList();
            }

            // The search is read a page at a time, in its own order; the other lists are short, sorted whole, then cut.
            var take = source == ScoutingSource.Search && !scan ? limit ?? DefaultSearchLimit : (int?)null;
            var page = await gameClient.GetPlayersAsync(
                source, focusId, pool, attributes, includeHidden, includeReport, take, stats, positions, cancellationToken);

            if (page.Search is not null)
            {
                page.Search.Filters = await searchClient.GetFiltersAsync(cancellationToken);
            }

            // The sort is stable: within a grade, players keep the game's own order. A ranking goes by the stat first.
            // Read again in full, the players are cut by the same minutes: a search that moved meanwhile can't leak one in.
            var kept = Rank(page.Players, p => p.StatGroups, minMinutes, sortKey).ToList();
            matching ??= minMinutes is null ? null : kept.Count;
            var players = (sortKey is null ? kept.OrderByDescending(p => p.Grade ?? -1) : kept.AsEnumerable())
                .Take(limit ?? (scan ? DefaultSearchLimit : int.MaxValue))
                .ToList();

            return Result.Ok(new ScoutedPlayerList
            {
                Source = source,
                Focus = focus,
                Pool = focus is null ? null : pool,
                Search = page.Search,
                Total = scan ? total ?? page.Total : page.Total,
                Matching = matching,
                Scanned = scanned,
                Players = players,
                HiddenDataMasked = includeHidden && players.Count > 0 && !players.Any(p => p.HasHiddenValues)
            });
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<ScoutedPlayerList>(new GameUnavailableError(exception.Message));
        }
    }

    // The players with the minutes asked for, by the stat the sort names (best first, those without it last); the order
    // they came in settles ties, and is kept when there is no sort.
    private static IEnumerable<T> Rank<T>(IEnumerable<T> players, Func<T, PlayerSeasonDetail?> detail, int? minMinutes, PlayerStatKey? sortKey)
    {
        var kept = minMinutes is { } least ? players.Where(p => Minutes(detail(p)) >= least) : players;

        if (sortKey is null)
        {
            return kept;
        }

        return kept
            .OrderBy(p => sortKey.ValueOf(detail(p)) is null)
            .ThenByDescending(p => sortKey.ValueOf(detail(p)) ?? 0);
    }

    private static int Minutes(PlayerSeasonDetail? detail)
    {
        return detail?.Usage.Minutes ?? -1;
    }

    private static Result<ScoutedPlayerList> Fail(string property, string message)
    {
        return Result.Fail<ScoutedPlayerList>(new ValidationError(property, [message]));
    }
}
