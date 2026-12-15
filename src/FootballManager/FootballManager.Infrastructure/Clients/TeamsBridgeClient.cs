using System.Globalization;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Database;
using FootballManager.Domain.Matches;
using FootballManager.Domain.Players;
using FootballManager.Domain.Teams;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Matches;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Dtos.Status;
using FootballManager.Infrastructure.Dtos.Teams;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// Reads other teams through the MCPFM plugin. A team is reached through a list that holds it (the user's league, or a
// competition of one of the user's fixtures, from the user's manager; or the game's search results, from the game) and
// read like the user's own: its fixture list, each match's numbers and lineups, its squad. The team goes along as the
// "team" context, which decides whose lineup a past match gives.
internal sealed class TeamsBridgeClient(GameBridge bridge, GameVocabulary vocabulary, DatabaseSearchBridgeClient search)
    : ITeamsGameClient
{
    // What the user's scouting can tell of another team's players, and their season.
    private static readonly string[] SquadPaths =
    [
        GameConstants.UniqueId, GameConstants.Name, GameConstants.Age, GameConstants.Positions, GameConstants.PositionMask,
        GameConstants.BestRole, GameConstants.IsInjured, GameConstants.AverageRating, .. GameConstants.Foot,
        .. GameConstants.PlayerSeasonStats
    ];

    private static List<string> SquadPathsFor(IReadOnlyCollection<PlayerStatGroup> statGroups)
    {
        // The season's numbers and the stat groups share some paths (minutes, appearances, xG).
        return [.. SquadPaths.Concat(PlayerStatConstants.PathsFor(statGroups)).Distinct()];
    }

    // Where each known team is, by id, once listed: its path, from the game root when found by the search.
    private readonly Dictionary<int, TeamPlace> _teams = [];

    public async Task<List<KnownTeam>> GetTeamsAsync(CancellationToken cancellationToken = default)
    {
        var known = new List<KnownTeam>();

        foreach (var (name, listPath, teams) in await ReadCompetitionsAsync(cancellationToken))
        {
            Add(known, teams, listPath, name);
        }

        return known;
    }

    public async Task<List<CompetitionTeams>> GetCompetitionTeamsAsync(CancellationToken cancellationToken = default)
    {
        var known = new List<KnownTeam>();
        var competitions = new List<CompetitionTeams>();

        foreach (var (name, listPath, teams) in await ReadCompetitionsAsync(cancellationToken))
        {
            // Remembers where each team is (the first list it's in), and lists every team the competition has.
            Add(known, teams, listPath, name);
            var all = new List<KnownTeam>();

            foreach (var item in teams.Items)
            {
                if (item.Values is { Id: { } id, Name: { } teamName } && all.All(team => team.Id != id))
                {
                    all.Add(new KnownTeam(id, teamName, name));
                }
            }

            competitions.Add(new CompetitionTeams(name, all));
        }

        return competitions;
    }

    // The user's league, then every other competition the user plays in this season (through the first of its fixtures),
    // each with its team list as the game gave it.
    private async Task<List<(string Name, string ListPath, BridgeListDto<BridgeTeamDto> Teams)>> ReadCompetitionsAsync(
        CancellationToken cancellationToken)
    {
        var league = bridge.GetRecordAsync<BridgeLeagueDto>(BridgeQuery.FromHuman().Props([TeamConstants.LeagueName]), cancellationToken);
        var leagueTeams = TeamListAsync(TeamConstants.LeagueTeams, cancellationToken);
        var fixtures = bridge.GetListAsync<BridgeFixtureDto>(
            BridgeQuery.FromHuman()
                .List(TeamConstants.OwnFixtures)
                .FixtureWindow()
                .Props([MatchConstants.Date, MatchConstants.Competition, MatchConstants.IsFriendly]),
            cancellationToken,
            gapsExpected: true);

        await Task.WhenAll(league, leagueTeams, fixtures);

        var leagueName = (await league).Values.Name ?? string.Empty;
        var result = new List<(string, string, BridgeListDto<BridgeTeamDto>)> { (leagueName, TeamConstants.LeagueTeams, await leagueTeams) };

        var competitions = (await fixtures).Items
            .Select((fixture, index) => (fixture.Values, Path: TeamConstants.Item(TeamConstants.OwnFixtures, index)))
            .Where(fixture => fixture.Values.IsFriendly != true && fixture.Values.Competition is { } name && name != leagueName)
            .GroupBy(fixture => fixture.Values.Competition!)
            .Select(group => (Name: group.Key, TeamsPath: $"{group.First().Path}.{TeamConstants.CompetitionTeams}"))
            .ToList();

        var lists = await Task.WhenAll(competitions.Select(competition => TeamListAsync(competition.TeamsPath, cancellationToken)));

        for (var i = 0; i < competitions.Count; i++)
        {
            result.Add((competitions[i].Name, competitions[i].TeamsPath, lists[i]));
        }

        return result;
    }

    public async Task<KnownTeam?> GetSearchedTeamAsync(int clubId, CancellationToken cancellationToken = default)
    {
        if (await search.LocateAsync(DatabaseRecordKind.Club, clubId, cancellationToken) is not { } club)
        {
            return null;
        }

        var path = $"{club}.{TeamConstants.MainTeam}";
        var team = await bridge.GetRecordAsync<BridgeSearchedTeamDto>(
            BridgeQuery.FromGame().Base(path).Props([GameConstants.UniqueId, GameConstants.Name, TeamConstants.DivisionName]),
            cancellationToken);

        if (team.Values is not { Id: { } id, Name: { } name })
        {
            return null;
        }

        _teams[id] = new TeamPlace(path, name, OnGame: true);
        return new KnownTeam(id, name, team.Values.League ?? string.Empty);
    }

    /// <summary>
    /// Makes the teams of a division known, reached through the place of a player of one of its clubs (his club's division's
    /// team list), so their squads can be read by id in this request. The paths are positional under that player's place:
    /// read the squads before looking for another player, which can move the game's search.
    /// </summary>
    internal void Learn(PlayerPlace place, string teamListPath, IReadOnlyList<(int? Id, string? Name)> teams)
    {
        // A team is reached by its place in the list, so a row without an id leaves its place empty.
        for (var i = 0; i < teams.Count; i++)
        {
            // A team the user's lists already reach keeps its stable path; one learnt through an earlier player is replaced by the
            // path that is valid now.
            if (teams[i] is { Id: { } id, Name: { } name } && (!_teams.TryGetValue(id, out var existing) || existing.Via is not null))
            {
                _teams[id] = new TeamPlace(TeamConstants.Item(teamListPath, i), name, place.Root == GameConstants.GameRoot, place);
            }
        }
    }

    /// <summary>
    /// Where a team is, for other clients to reach it (its squad): the root its path starts from, the path, and its name.
    /// Null for a team neither the user's competitions nor the game's search have listed.
    /// </summary>
    public async Task<(string Root, string Path, string Name)?> LocateAsync(int teamId, CancellationToken cancellationToken = default)
    {
        if (!_teams.ContainsKey(teamId))
        {
            await GetTeamsAsync(cancellationToken);
        }

        if (!_teams.ContainsKey(teamId))
        {
            await GetSearchedTeamAsync(teamId, cancellationToken);
        }

        return _teams.TryGetValue(teamId, out var team)
            ? (team.OnGame ? GameConstants.GameRoot : GameConstants.HumanRoot, team.Path, team.Name)
            : null;
    }

    public async Task<TeamSeason> GetSeasonAsync(
        int teamId, IReadOnlyCollection<PlayerStatGroup> statGroups, CancellationToken cancellationToken = default)
    {
        if (!_teams.ContainsKey(teamId))
        {
            await GetTeamsAsync(cancellationToken);
        }

        var team = _teams.TryGetValue(teamId, out var known)
            ? known
            : throw new ArgumentException($"Team {teamId} isn't in the user's league or competitions.", nameof(teamId));

        return await OwnTeam.ReadOtherTeamAsync(bridge, () => ReadSeasonAsync(teamId, team, statGroups, cancellationToken));
    }

    // One read: the squad's rows with every stat group, read the way get_team reads a squad (the team as context, the season's
    // numbers named too): a squad read without the team context left out the goals of players, so their goalsPer90 (and
    // goals minus xG) came back unavailable. The team goes along as the current one, so the user's own is put back after.
    // The fixture list is sized as when the team was listed: a cup team's path goes through the user's fixtures by index.
    public async Task<List<Player>> GetSquadAsync(int teamId, CancellationToken cancellationToken = default)
    {
        if (!_teams.ContainsKey(teamId))
        {
            await GetTeamsAsync(cancellationToken);
        }

        var team = _teams.TryGetValue(teamId, out var known)
            ? known
            : throw new ArgumentException($"Team {teamId} isn't in the user's league or competitions.", nameof(teamId));

        return await OwnTeam.ReadOtherTeamAsync(bridge, () => ReadSquadAsync(teamId, team, cancellationToken));
    }

    private async Task<List<Player>> ReadSquadAsync(int teamId, TeamPlace team, CancellationToken cancellationToken)
    {
        var groups = Enum.GetValues<PlayerStatGroup>();

        // A path through a player's place is positional and the game's search can replace what it leads to: the team there must
        // be the one asked for, or the club fails (and its squad is never kept as another's).
        if (team.Via is not null)
        {
            var at = await bridge.GetRecordAsync<BridgeTeamDto>(
                OnTeam(team).Base(team.Path).Props([GameConstants.UniqueId]), cancellationToken);

            if (at.Values.Id != teamId)
            {
                throw new Application.Exceptions.GameUnavailableException(
                    $"The path to {team.Name} no longer leads to it (the game's search has moved on).");
            }
        }

        var squad = await bridge.GetListAsync<BridgePlayerDto>(
            OnTeam(team)
                .List($"{team.Path}.{TeamConstants.Players}")
                .Props(SquadPathsFor(groups).Concat(ContractConstants.CostProperties).Distinct()),
            cancellationToken,
            gapsExpected: true);

        // One empty row (the game busy processing) spoils a peer pool: the club is read as failed, not as short.
        var identity = await ListIdentity.RequireAsync(bridge, squad.Items, $"players of {team.Name}", tolerateSome: false, cancellationToken);

        // The contract (the wage this player's club pays, the whole contract's wage, the end, the value) comes with each
        // player, for the cost of a candidate. A path the game left pending or rejected stays null: unknown, not zero.
        return identity.Kept
            .Select(row =>
            {
                var player = row.Values.BuildAdapter().AddParameters(MappingConfig.StatGroupsParameter, groups).AdaptToType<Player>();
                var unanswered = (row.Pending ?? []).Concat((IEnumerable<string>?)row.Errors?.Keys ?? []).ToList();
                player.StatusesUnread = true;
                player.Contract = row.Values.Adapt<PlayerContract>();
                player.ContractIncomplete = unanswered.Intersect(ContractConstants.CostProperties).Any();
                player.ClubWageUnanswered = unanswered.Contains(ContractConstants.Wage);
                return player;
            })
            .ToList();
    }

    public async Task<DateOnly?> GetGameDateAsync(CancellationToken cancellationToken = default)
    {
        var record = await bridge.GetRecordAsync<BridgeGameDateDto>(
            BridgeQuery.FromGame().Props([StatusConstants.GameDate]), cancellationToken);

        return DateOnly.TryParse(record.Values?.Date, CultureInfo.InvariantCulture, out var day) ? day : null;
    }

    // Five reads in all, each over the whole fixture list (rows in the same order): the summaries with the lineup in
    // possession, the home side's numbers, the away side's, the lineup out of possession; and the squad. A busy game can leave values pending, so each list is read once more when it does
    // (GetListAnsweredAsync).
    private async Task<TeamSeason> ReadSeasonAsync(
        int teamId, TeamPlace team, IReadOnlyCollection<PlayerStatGroup> statGroups,
        CancellationToken cancellationToken)
    {
        var (path, name) = (team.Path, team.Name);
        var fixtureList = $"{path}.{TeamConstants.FixtureList}";

        var keys = vocabulary.KeysAsync(cancellationToken);
        var fixtures = bridge.GetListAnsweredAsync<BridgeFixtureDto>(
            OnTeam(team).List(fixtureList).Context(TacticConstants.InPossession, true).Props(MatchConstants.Summary),
            cancellationToken,
            gapsExpected: true);
        var homeStats = SidesAsync(team, fixtureList, isHome: true, cancellationToken);
        var awayStats = SidesAsync(team, fixtureList, isHome: false, cancellationToken);
        var withoutBall = bridge.GetListAnsweredAsync<BridgeMatchLineupDto>(
            OnTeam(team).List(fixtureList).Context(TacticConstants.InPossession, false).Props([MatchConstants.Lineup]),
            cancellationToken,
            gapsExpected: true);
        var squad = bridge.GetListAnsweredAsync<BridgePlayerDto>(
            OnTeam(team).List($"{path}.{TeamConstants.Players}").Props(SquadPathsFor(statGroups)),
            cancellationToken,
            gapsExpected: true);

        await Task.WhenAll(keys, fixtures, homeStats, awayStats, withoutBall, squad);

        // What the game still left pending after the second read, so the report can say it's incomplete.
        var unanswered = GameBridge.Unanswered(await fixtures)
            .Concat(GameBridge.Unanswered(await homeStats))
            .Concat(GameBridge.Unanswered(await awayStats))
            .Concat(GameBridge.Unanswered(await withoutBall))
            .Concat(GameBridge.Unanswered(await squad))
            .Distinct()
            .ToList();

        // The season of one team (get_team), which names lineups from the squad: like get_squad, a few rows the game left empty
        // are named by their id or left out, with the rest of the read standing.
        var squadIdentity = await ListIdentity.RequireAsync(bridge, (await squad).Items, $"players of {name}", tolerateSome: true, cancellationToken);

        // The fixtures are paired with the stats lists by place, so blank ones stay in the list (undated rows are left out
        // below); the read fails when the game is busy, and what was left out is logged.
        var fixtureIdentity = await ListIdentity.RequireRowsAsync(
            bridge, (await fixtures).Items, $"fixtures of {name}", tolerateSome: true, ListIdentity.FixtureAnomaly((await fixtures).Items), _ => null,
            cancellationToken, missing: ListIdentity.FixtureMissing((await fixtures).Items));

        ListIdentity.Log(bridge, fixtureIdentity, "fixture", ListIdentity.FixtureMissing((await fixtures).Items));

        // A match names its players by their place in the game's database, which the squad's rows give.
        var players = squadIdentity.Kept
            .Where(player => player.Source?.Index is not null)
            .GroupBy(player => player.Source!.Index!.Value)
            .ToDictionary(
                group => group.Key,
                group => Unread(group.First().Values.BuildAdapter().AddParameters(MappingConfig.StatGroupsParameter, statGroups).AdaptToType<Player>()));

        var names = await keys;
        var home = (await homeStats).Items;
        var away = (await awayStats).Items;
        var outOfPossession = (await withoutBall).Items;

        // The stats lists follow the fixture list row for row: undated fixtures are left out after pairing.
        var matches = (await fixtures).Items
            .Select((fixture, index) => (Fixture: fixture.Values, Index: index))
            .Where(row => row.Fixture.HasDate)
            .Select(row => Match(
                teamId,
                row.Fixture,
                home.ElementAtOrDefault(row.Index)?.Values.Stats,
                away.ElementAtOrDefault(row.Index)?.Values.Stats,
                outOfPossession.ElementAtOrDefault(row.Index)?.Values.Entries ?? [],
                players,
                names));

        return new TeamSeason
        {
            TeamId = teamId,
            TeamName = name,
            Matches = matches.ToList(),
            Squad = players.Values.ToList(),
            Unanswered = unanswered
        };
    }

    // The squad paths don't ask for the statuses: availability can't be told from the empty list.
    private static Player Unread(Player player)
    {
        player.StatusesUnread = true;
        return player;
    }

    // The team as context, and the fixture list sized like the user's (its path may go through the user's fixtures).
    private static BridgeQuery OnTeam(TeamPlace team)
    {
        var root = team.OnGame ? BridgeQuery.FromGame() : BridgeQuery.FromHuman();

        // A team reached through a player's place needs that place's own contexts (a competition's stats table, say).
        return (team.Via is { } via ? via.On(root) : root)
            .FixtureWindow()
            .Ref(TeamConstants.TeamContext, team.Path);
    }

    // A team is reached by its place in its list, so the list is kept whole: a team the game sent without a name but with
    // an id is named "team {id}" in place; one with neither stays unnamed and is skipped when the list is walked. The
    // list has no warnings channel, so what was missing is logged.
    private async Task<BridgeListDto<BridgeTeamDto>> TeamListAsync(string path, CancellationToken cancellationToken)
    {
        var teams = await bridge.GetListAsync<BridgeTeamDto>(
            BridgeQuery.FromHuman().FixtureWindow().List(path).Props([GameConstants.UniqueId, GameConstants.Name]),
            cancellationToken,
            gapsExpected: true);

        var identity = await ListIdentity.RequireNamedAsync(
            bridge, teams.Items, "teams of a competition", tolerateSome: true, GameConstants.Name,
            team => team.Name, (team, name) => team.Name = name, team => team.Id, "team", cancellationToken);

        ListIdentity.Log(bridge, identity, "team");

        return teams;
    }

    // A team keeps the first list it's found in; it's reached by its place in that list.
    private void Add(List<KnownTeam> known, BridgeListDto<BridgeTeamDto> teams, string listPath, string competition)
    {
        for (var i = 0; i < teams.Items.Count; i++)
        {
            if (teams.Items[i].Values is { Id: { } id, Name: { } name } && known.All(team => team.Id != id))
            {
                known.Add(new KnownTeam(id, name, competition));
                _teams[id] = new TeamPlace(TeamConstants.Item(listPath, i), name, OnGame: false);
            }
        }
    }

    private static TeamMatch Match(
        int teamId, BridgeFixtureDto fixture, BridgeTeamMatchStatsDto? home, BridgeTeamMatchStatsDto? away,
        List<BridgeLineupEntryDto> withoutBall, Dictionary<int, Player> players, TacticKeys keys)
    {
        var summary = fixture.Adapt<MatchSummary>();
        summary.TeamId = teamId;

        // Friendlies and matches to come carry no numbers worth reading.
        if (!summary.IsPlayed || summary.IsFriendly)
        {
            return new TeamMatch { Summary = summary };
        }

        var isHome = summary.Venue == Venue.Home;
        var withBall = fixture.Lineup ?? [];
        summary.Formation = LineupShapes.Of(withBall);
        summary.OutOfPossessionFormation = LineupShapes.Of(withoutBall);

        var stats = (isHome ? home : away).Adapt<TeamMatchStats?>();
        var opponentStats = (isHome ? away : home).Adapt<TeamMatchStats?>();

        // A result the game only simulated has no numbers: zero shots and zero xG on both sides.
        var simulated = Empty(stats) && Empty(opponentStats);

        return new TeamMatch
        {
            Summary = summary,
            Stats = simulated ? null : stats,
            OpponentStats = simulated ? null : opponentStats,
            Lineup = Lineup(withBall, withoutBall, players, keys)
        };
    }

    // One side's numbers in every fixture of the list.
    private Task<BridgeListDto<BridgeMatchSideDto>> SidesAsync(
        TeamPlace team, string fixtureList, bool isHome, CancellationToken cancellationToken)
    {
        return bridge.GetListAnsweredAsync<BridgeMatchSideDto>(
            OnTeam(team).List(fixtureList).Context(MatchConstants.IsHomeTeam, isHome).Props([MatchConstants.TeamStats]),
            cancellationToken,
            gapsExpected: true);
    }

    // The match's players in selection order, each with his position and role in both phases (see LineupPairing).
    private static List<TeamLineupEntry> Lineup(
        List<BridgeLineupEntryDto> withBall, List<BridgeLineupEntryDto> withoutBall, Dictionary<int, Player> players, TacticKeys keys)
    {
        var outOfPossession = LineupPairing.OutOfPossessionBySlot(withBall, withoutBall);

        return withBall.OrderBy(entry => entry.TeamSelectionIndex).Select(entry =>
        {
            var player = entry.Player?.Index is { } index ? players.GetValueOrDefault(index) : null;
            var other = entry.TeamSelectionIndex is { } slot ? outOfPossession.GetValueOrDefault(slot) : null;

            return new TeamLineupEntry
            {
                PlayerId = player?.Id,
                Name = player?.Name,
                IsStarter = LineupShapes.IsStarter(entry),
                InPossessionPosition = entry.Position is { } mask ? PositionMasks.ToPosition(mask) : null,
                InPossessionRole = entry.PositionRole is { } role ? keys.InPossessionRoles.GetValueOrDefault(role) : null,
                OutOfPossessionPosition = other?.Position is { } otherMask ? PositionMasks.ToPosition(otherMask) : null,
                OutOfPossessionRole = other?.PositionRole is { } otherRole ? keys.OutOfPossessionRoles.GetValueOrDefault(otherRole) : null
            };
        }).ToList();
    }

    private static bool Empty(TeamMatchStats? stats)
    {
        return stats is null || ((stats.Shots ?? 0) == 0 && (stats.ExpectedGoals ?? 0) == 0);
    }
}

// A known team's path from its root, and the player's place it was reached through when it was found that way.
internal sealed record TeamPlace(string Path, string Name, bool OnGame, PlayerPlace? Via = null);
