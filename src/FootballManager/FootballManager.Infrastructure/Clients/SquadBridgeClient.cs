using FootballManager.Application.Interfaces;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Dtos.Teams;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// Reads the squad through the MCPFM plugin. Which paths make up a player lives here, so new fields never need a plugin
// release.
internal sealed class SquadBridgeClient(GameBridge bridge, GameVocabulary vocabulary) : ISquadGameClient
{
    public async Task<Squad> GetSquadAsync(
        IReadOnlyCollection<AttributeDefinition> attributes,
        bool includeAbility,
        bool includeStats,
        IReadOnlyCollection<PlayerStatGroup> statGroups,
        bool includeContracts = false,
        CancellationToken cancellationToken = default)
    {
        var human = await bridge.GetRecordAsync<BridgeHumanDto>(
            BridgeQuery.FromHuman().Props([GameConstants.TeamName]), cancellationToken);

        var statusKeys = vocabulary.StatusKeysAsync(cancellationToken);
        var squad = await bridge.GetSquadAsync<BridgePlayerDto>(
            PlayerPaths(attributes, includeAbility, includeStats, statGroups, includeContracts), cancellationToken);

        var (players, warnings, _) = await ReadPlayersAsync(
            squad.Items, attributes, includeStats, statGroups, includeContracts, await statusKeys, "players of the squad", "player", cancellationToken);

        return new Squad
        {
            TeamName = human.Values.TeamName ?? string.Empty,
            Players = players,
            Warnings = warnings.Count > 0 ? warnings : null
        };
    }

    // Another squad of the club (reserves, a youth team) is a team of its own: its players are the list at its path, read with it
    // as the game's "team" context, as get_team reads a squad (the stats come pending without it). That makes it the current team, so
    // the user's own goes back after (OwnTeam.ReadOtherTeamAsync). The squads' ids are read apart, without a context, to tell who is
    // in more than one. A squad with no players is a valid answer.
    public async Task<Squad> GetClubSquadAsync(
        ClubTeam team,
        IReadOnlyCollection<ClubTeam> clubTeams,
        IReadOnlyCollection<AttributeDefinition> attributes,
        bool includeAbility,
        bool includeStats,
        IReadOnlyCollection<PlayerStatGroup> statGroups,
        bool includeContracts = false,
        CancellationToken cancellationToken = default)
    {
        // Read first: a read that fails after it was started would leave its task unobserved.
        var statusKeys = await vocabulary.StatusKeysAsync(cancellationToken);
        var path = TeamConstants.Item(TeamConstants.ClubTeams, team.ListIndex);
        var paths = PlayerPaths(attributes, includeAbility, includeStats, statGroups, includeContracts);

        // The list is positional: the team there must still be the one chosen, or another squad would be read as it.
        var at = await bridge.GetRecordAsync<BridgeClubTeamDto>(
            BridgeQuery.FromHuman().Base(path).Props([GameConstants.UniqueId]), cancellationToken);

        if (at.Values.Id != team.Id)
        {
            throw new Application.Exceptions.GameUnavailableException(
                $"The club's team list no longer has {team.Name} at its place: ask for get_club_teams again.");
        }

        // The game may answer some rows before it has built their values: read once more, and say what stays pending.
        var list = await OwnTeam.ReadOtherTeamAsync(bridge, () => bridge.GetListAnsweredAsync<BridgePlayerDto>(
            BridgeQuery.FromHuman()
                .FixtureWindow()
                .Ref(TeamConstants.TeamContext, path)
                .List($"{path}.{TeamConstants.Players}")
                .Props(paths),
            cancellationToken,
            gapsExpected: true));

        var (players, warnings, kept) = await ReadPlayersAsync(
            list.Items, attributes, includeStats, statGroups, includeContracts, statusKeys, $"players of {team.Name}", "player", cancellationToken);

        // A row named but without its id would be published with an invented id (0): leave it out and say so.
        var noId = Enumerable.Range(0, players.Count).Where(index => kept[index].Values.Id is null).ToList();

        if (noId.Count > 0)
        {
            warnings.Add($"The game left the id ({GameConstants.UniqueId}) of {string.Join(", ", noId.Select(index => players[index].Name))} unanswered: left out of {team.Name}'s list, not missing from the squad. Ask again in a moment.");
            players = players.Where((_, index) => !noId.Contains(index)).ToList();
            kept = kept.Where((_, index) => !noId.Contains(index)).ToList();
        }

        // An injury flag or status list left unanswered would read as fit: that player's availability is unknown instead.
        string[] availability = [GameConstants.IsInjured, GameConstants.Statuses, GameConstants.TeamStatuses];
        var statusesUnread = new List<string>();

        for (var index = 0; index < players.Count; index++)
        {
            var unansweredHere = (kept[index].Pending ?? []).Concat((IEnumerable<string>?)kept[index].Errors?.Keys ?? []).Intersect(availability).ToList();

            if (unansweredHere.Count > 0)
            {
                players[index].StatusesUnread = true;
                statusesUnread.Add($"{players[index].Name} ({string.Join(", ", unansweredHere)})");
            }
        }

        if (statusesUnread.Count > 0)
        {
            warnings.Add($"The game left the injury or statuses of {string.Join("; ", statusesUnread)} unanswered: their availability (nextMatch) is unknown, not fit. Ask again in a moment.");
        }

        // Season numbers the game left unanswered are unknown, not zero.
        var statPaths = (includeStats ? GameConstants.PlayerSeasonStats : []).Concat(PlayerStatConstants.PathsFor(statGroups)).ToHashSet();
        var unanswered = GameBridge.Unanswered(list).Where(statPaths.Contains).ToList();

        if (unanswered.Count > 0)
        {
            warnings.Add($"The game left {string.Join(", ", unanswered)} unanswered for some players of {team.Name}: a missing number there is unknown, not zero. Ask again in a moment.");
        }

        // Any other value left unanswered (attributes, ability, contract, ...) is unknown too; the identity and the availability are
        // said above. A hidden value the game never answered is not the game masking it.
        var handled = statPaths.Concat(availability).Append(GameConstants.UniqueId).Append(GameConstants.Name).ToHashSet();
        var otherUnanswered = GameBridge.Unanswered(list).Where(path => !handled.Contains(path)).ToList();

        if (otherUnanswered.Count > 0)
        {
            warnings.Add($"The game left {string.Join(", ", otherUnanswered)} unanswered for some players of {team.Name}: a missing value there is unknown, not zero or none. Ask again in a moment.");
        }

        var hiddenUnread = includeAbility && otherUnanswered.Any(path =>
            path is GameConstants.CurrentAbility or GameConstants.PotentialAbility || path.StartsWith("Attribute", StringComparison.Ordinal));

        var others = new List<(string Key, HashSet<int> Ids)>();
        var partly = new List<string>();

        foreach (var other in clubTeams.Where(t => t.Id != team.Id))
        {
            var otherPath = TeamConstants.Item(TeamConstants.ClubTeams, other.ListIndex);
            var idsQuery = BridgeQuery.FromHuman().List($"{otherPath}.{TeamConstants.Players}").Props([GameConstants.UniqueId]);
            var ids = await bridge.GetListAsync<BridgePlayerDto>(idsQuery, cancellationToken, gapsExpected: true);

            // A row without its id would drop a player from the membership: read once more, and say what stays unread.
            if (ids.Items.Any(row => row.Values.Id is null))
            {
                ids = await bridge.GetListAsync<BridgePlayerDto>(idsQuery, cancellationToken, gapsExpected: true);
            }

            if (ids.Items.Any(row => row.Values.Id is null))
            {
                partly.Add(other.Name);
            }

            others.Add((other.Key, ids.Items.Where(row => row.Values.Id is not null).Select(row => row.Values.Id!.Value).ToHashSet()));
        }

        if (partly.Count > 0)
        {
            warnings.Add($"The game left the id of some players of {string.Join(", ", partly)} unanswered: alsoInSquads may miss those squads for a player, so a missing entry there is unknown, not 'only in this squad'. Ask again in a moment.");
        }

        foreach (var player in players)
        {
            var also = others.Where(other => other.Ids.Contains(player.Id)).Select(other => other.Key).ToList();
            player.AlsoInSquads = also.Count > 0 ? also : null;
        }

        if (players.Count == 0)
        {
            warnings.Add($"{team.Name} has no players now (the game's player count for it is {team.PlayerCount?.ToString() ?? "unknown"}): an empty squad, not a failed read.");
        }

        return new Squad
        {
            TeamName = team.Name,
            Players = players,
            HiddenUnread = hiddenUnread,
            Warnings = warnings.Count > 0 ? warnings : null
        };
    }

    // The club's squads are the items of Club.Teams. The first team is the one with the main team's id; the highest and second-highest
    // youth teams ("youth1", "youth2") and the reserves ("reserves") are found by their ids; any other is "team<id>". What the game left
    // unanswered is said in the warnings: Division.Name (pending for the youth teams) leaves the league unknown, PlayerCount is
    // counted from the player list only when it came pending, and a key that couldn't be looked up is named.
    public async Task<ClubTeams> GetClubTeamsAsync(CancellationToken cancellationToken = default)
    {
        var query = BridgeQuery.FromHuman().List(TeamConstants.ClubTeams).Props([GameConstants.UniqueId, GameConstants.Name, TeamConstants.DivisionName, TeamConstants.PlayerCount]);
        var rows = await bridge.GetListAsync<BridgeClubTeamDto>(query, cancellationToken, gapsExpected: true);

        // A squad whose id or name the game hasn't built yet can't be listed: read once more before saying it's missing.
        if (rows.Items.Any(IsUnread))
        {
            rows = await bridge.GetListAsync<BridgeClubTeamDto>(query, cancellationToken, gapsExpected: true);
        }

        var warnings = new List<string>();
        var unread = rows.Items.Count(IsUnread);

        if (unread > 0)
        {
            warnings.Add($"The game left the id or name of {unread} of the club's squads unanswered: they are missing from this list, which is not the whole club. Ask again in a moment.");
        }

        var mainId = (await IdAsync(TeamConstants.OwnTeam, "first", required: true, cancellationToken)).Id;
        var keyed = new Dictionary<int, string> { [mainId!.Value] = "first" };
        var unresolved = new List<string>();

        foreach (var (path, key) in new[] { (TeamConstants.HighestYouthTeam, "youth1"), (TeamConstants.SecondYouthTeam, "youth2"), (TeamConstants.ReservesTeam, "reserves") })
        {
            var (id, problem) = await IdAsync(path, key, required: false, cancellationToken);

            if (id is { } known)
            {
                keyed.TryAdd(known, key);
            }

            if (problem is not null)
            {
                warnings.Add(problem);
                unresolved.Add(key);
            }
        }

        var teams = new List<ClubTeam>();
        var leagueUnknown = new List<string>();

        for (var index = 0; index < rows.Items.Count; index++)
        {
            var row = rows.Items[index];

            if (row.Values is not { Id: { } id, Name: { } name } values || teams.Any(t => t.Id == id))
            {
                continue;
            }

            var unanswered = (row.Pending ?? []).Concat(row.Errors?.Keys ?? Enumerable.Empty<string>()).ToList();

            if (unanswered.Contains(TeamConstants.DivisionName))
            {
                leagueUnknown.Add(name);
            }

            var count = values.PlayerCount;

            if (count is null || unanswered.Contains(TeamConstants.PlayerCount))
            {
                try
                {
                    var players = await bridge.GetListAsync<BridgePlayerDto>(
                        BridgeQuery.FromHuman().List($"{TeamConstants.Item(TeamConstants.ClubTeams, index)}.{TeamConstants.Players}").Props([GameConstants.UniqueId]),
                        cancellationToken,
                        gapsExpected: true);
                    count = players.Items.Count;
                }
                catch (Application.Exceptions.GameUnavailableException exception)
                {
                    count = null;
                    warnings.Add($"The player count of {name} wasn't answered and its player list couldn't be read ({exception.Message}): playerCount is unknown, not zero.");
                }
            }

            teams.Add(new ClubTeam
            {
                Id = id,
                Key = keyed.GetValueOrDefault(id, $"team{id}"),
                Name = name,
                League = string.IsNullOrWhiteSpace(values.League) ? null : values.League,
                PlayerCount = count,
                IsFirstTeam = id == mainId,
                ListIndex = index
            });
        }

        if (!teams.Any(t => t.IsFirstTeam))
        {
            throw new Application.Exceptions.GameUnavailableException("The game's list of the club's teams doesn't hold the user's own team.");
        }

        if (leagueUnknown.Count > 0)
        {
            warnings.Add($"The game left the league of {string.Join(", ", leagueUnknown)} unanswered: league is unknown there, not 'none'.");
        }

        return new ClubTeams { Teams = teams.OrderByDescending(t => t.IsFirstTeam).ToList(), Warnings = warnings.Count > 0 ? warnings : null, Unread = unread, UnresolvedKeys = unresolved };
    }

    // The record is there (the game named its source) but its id came pending or rejected: not the same as no team at all.
    private static bool IsIdUnanswered(BridgeRecordDto<BridgeClubTeamDto> record) =>
        record.Values.Id is null && record.Source is not null
        && ((record.Pending ?? []).Contains(GameConstants.UniqueId) || (record.Errors?.ContainsKey(GameConstants.UniqueId) ?? false));

    private static bool IsUnread(BridgeRecordDto<BridgeClubTeamDto> row) => row.Values is not { Id: not null, Name: not null };

    // A team's id by its path. Null with no problem when the game answers none (a club without reserves: no record there); null with
    // a problem to say when the read itself failed or the team is there but its id stayed unanswered (read once more first). The
    // user's own team is required.
    private async Task<(int? Id, string? Problem)> IdAsync(string path, string key, bool required, CancellationToken cancellationToken)
    {
        try
        {
            var query = BridgeQuery.FromHuman().Base(path).Props([GameConstants.UniqueId]);
            var record = await bridge.GetRecordAsync<BridgeClubTeamDto>(query, cancellationToken);

            if (IsIdUnanswered(record))
            {
                record = await bridge.GetRecordAsync<BridgeClubTeamDto>(query, cancellationToken);
            }

            if (record.Values.Id is null && required)
            {
                throw new Application.Exceptions.GameUnavailableException($"The game didn't answer for the user's own team ({path}).");
            }

            if (IsIdUnanswered(record))
            {
                return (null, $"The game left the id of the club's '{key}' team ({path}.{GameConstants.UniqueId}) unanswered: its key isn't set, so it may show as team<id>.");
            }

            return (record.Values.Id, null);
        }
        catch (Application.Exceptions.GameUnavailableException exception) when (!required)
        {
            return (null, $"The club's '{key}' team ({path}) couldn't be read ({exception.Message}): its key isn't set, so it may show as team<id>.");
        }
    }

    // The parts that cost reads of their own, each only when asked for: the squad's registration per competition (the lists
    // name players by their place in the game's database, which the squad rows' source gives) and the bans and cards of each
    // player. The players are matched to the rows by id.
    public async Task AddExtrasAsync(Squad squad, SquadExtras extras, CancellationToken cancellationToken = default)
    {
        if (!extras.Any)
        {
            return;
        }

        var paths = new List<string> { GameConstants.UniqueId };

        if (extras.Discipline)
        {
            paths.Add(GameConstants.BansOverview);
        }

        var ineligibility = vocabulary.IneligibilityKeysAsync(cancellationToken);
        var rows = bridge.GetSquadAsync<BridgePlayerDto>(paths, cancellationToken);
        var comps = extras.Registration
            ? bridge.GetListAsync<BridgeSquadRegistrationDto>(
                BridgeQuery.FromHuman().List(GameConstants.SquadRegistrationComps).WithHumanAndTeam().Props(GameConstants.RegistrationProperties),
                cancellationToken,
                gapsExpected: true)
            : null;
        var next = extras.Registration
            ? bridge.GetRecordAsync<BridgeNextFixtureCompetitionDto>(
                BridgeQuery.FromHuman().Props([GameConstants.NextFixtureCompetitionId]), cancellationToken)
            : null;

        await Task.WhenAll(new Task?[] { ineligibility, rows, comps, next }.OfType<Task>());

        var byId = (await rows).Items
            .Where(row => row.Values.Id is not null)
            .GroupBy(row => row.Values.Id!.Value)
            .ToDictionary(group => group.Key, group => group.First());
        var warnings = new List<string>();

        if (extras.Discipline)
        {
            var unread = new List<string>();

            foreach (var player in squad.Players)
            {
                if (!byId.TryGetValue(player.Id, out var row) || row.Values.BansOverview is null)
                {
                    unread.Add(player.Name);
                    continue;
                }

                (player.Suspensions, player.Discipline) = SquadExtrasMapper.Discipline(row.Values.BansOverview);
            }

            if (unread.Count > 0)
            {
                warnings.Add($"The game didn't send the bans and cards of {string.Join(", ", unread)}: no suspension or card count there means unread, not none. Ask again in a moment.");
            }
        }

        if (comps is not null && next is not null)
        {
            var rowsRead = (await comps).Items.Where(item => item.Values.CompetitionId is not null).ToList();
            var competitions = rowsRead.Select(item => item.Values).ToList();
            var listsRead = rowsRead.Select(item => SquadExtrasMapper.ListsRead(item.Values, item.Pending, item.Errors?.Keys)).ToList();
            var nextRecord = await next;
            var nextAnswered = !(nextRecord.Pending ?? []).Contains(GameConstants.NextFixtureCompetitionId)
                               && !(nextRecord.Errors ?? []).ContainsKey(GameConstants.NextFixtureCompetitionId);
            var mapped = SquadExtrasMapper.Competitions(competitions, nextAnswered ? nextRecord.Values.CompetitionId : null);

            squad.Registrations = mapped;

            var noIndex = new List<string>();

            foreach (var player in squad.Players)
            {
                if (byId.TryGetValue(player.Id, out var row) && row.Source?.Index is { } index)
                {
                    player.Registrations = SquadExtrasMapper.Registrations(index, player.TrialUntil is not null, competitions, mapped, listsRead);
                }
                else
                {
                    noIndex.Add(player.Name);
                }
            }

            var unreadComps = mapped.Where((_, i) => !listsRead[i]).Select(comp => comp.Competition).ToList();

            if (unreadComps.Count > 0)
            {
                warnings.Add($"The game left the registered/unregistered lists of {string.Join(", ", unreadComps)} unanswered: no player status is given for them (not exempt), and nextMatch can't check them. Ask again in a moment.");
            }

            if (noIndex.Count > 0)
            {
                warnings.Add($"The registration of {string.Join(", ", noIndex)} couldn't be matched (the game didn't send his place in its database): no registration status for them.");
            }

            if (mapped.Count == 0)
            {
                warnings.Add("The game sent no list of registration competitions (not read, or the club registers none): no registration status or nextMatch check.");
            }
            else if (!nextAnswered)
            {
                warnings.Add("The competition of the next match wasn't read, so nextMatch doesn't check the registration for it; registrations still list every competition.");
            }
            else if (mapped.All(comp => !comp.IsNextMatchCompetition))
            {
                warnings.Add("The next match's competition isn't among the competitions the club registers a squad for (the registration list was read), so nextMatch has no registration check.");
            }
        }

        if (warnings.Count > 0)
        {
            squad.Warnings = [.. squad.Warnings ?? [], .. warnings];
        }
    }

    // The club's players on loan elsewhere are a list of their own ("Club.PlayersOutOnLoan", as the scouting editor reads it),
    // read with the same paths as the squad's players plus the loan club (LoanClub.Name) and the loan end date (LoanContract.EndDate).
    public async Task<LoanedOut> GetLoanedOutAsync(
        IReadOnlyCollection<AttributeDefinition> attributes,
        bool includeAbility,
        bool includeStats,
        IReadOnlyCollection<PlayerStatGroup> statGroups,
        bool includeContracts = false,
        CancellationToken cancellationToken = default)
    {
        var statusKeys = vocabulary.StatusKeysAsync(cancellationToken);
        var loaned = await bridge.GetListAsync<BridgePlayerDto>(
            BridgeQuery.FromHuman()
                .List(TeamConstants.OutOnLoan)
                .WithHumanAndTeam()
                .Props([
                    .. PlayerPaths(attributes, includeAbility, includeStats, statGroups, includeContracts),
                    TeamConstants.LoanClubName,
                    TeamConstants.LoanEndDate,
                    .. includeContracts ? ContractConstants.LoanProperties : []
                ]),
            cancellationToken);

        var (players, warnings, rows) = await ReadPlayersAsync(
            loaned.Items, attributes, includeStats, statGroups, includeContracts, await statusKeys, "players on loan", "loaned-out player", cancellationToken);

        // LoanContract.IsValid is read with the squad's paths: on a player on loan out it means the loan away, not a loan in.
        players.ForEach(player => player.IsOnLoanIn = false);

        // The rows kept and the players made from them are in the same order: no matching by id (which may be missing or repeated).
        for (var index = 0; index < players.Count; index++)
        {
            players[index].LoanClub = rows[index].Values.LoanClubName is { Length: > 0 } club ? club : null;
            players[index].LoanEndDate = rows[index].Values.LoanEndDate is { Length: > 0 } end ? end : null;
        }

        return new LoanedOut(players, warnings);
    }

    private async Task<(List<Player> Players, List<string> Warnings, List<BridgeRecordDto<BridgePlayerDto>> Rows)> ReadPlayersAsync(
        IReadOnlyList<BridgeRecordDto<BridgePlayerDto>> rows, IReadOnlyCollection<AttributeDefinition> attributes, bool includeStats,
        IReadOnlyCollection<PlayerStatGroup> statGroups, bool includeContracts, Dictionary<long, string> statusKeys,
        string what, string noun, CancellationToken cancellationToken)
    {
        var ineligibilityKeys = await vocabulary.IneligibilityKeysAsync(cancellationToken);

        var identity = await ListIdentity.RequireAsync(bridge, rows, what, tolerateSome: true, cancellationToken);
        var items = identity.Kept;
        var warnings = ListIdentity.Warnings([.. identity.Labelled.Cast<object>()], identity.Dropped, noun);

        var players = items
            .Select(p => p.Values)
            .ToList()
            .BuildAdapter()
            .AddParameters(MappingConfig.StatusKeysParameter, statusKeys)
            .AddParameters(MappingConfig.IneligibilityKeysParameter, ineligibilityKeys)
            .AddParameters(MappingConfig.StatGroupsParameter, statGroups)
            .AdaptToType<List<Player>>();

        // The season's numbers are read as the base of the stat groups' rates; they only go out when asked for.
        if (!includeStats)
        {
            players.ForEach(player => player.SeasonStats = null);
        }

        // The squad status and the loan's terms are the contract's: they only go out with it.
        if (!includeContracts)
        {
            players.ForEach(player => (player.SquadStatus, player.Loan) = (null, null));
        }

        if (includeContracts)
        {
            // The game sends some values only once a screen asks for them (the wage needs the team's context), and
            // rejects a path it doesn't know: either way the value stays null, which reads as "doesn't apply". The
            // player is flagged so the answer can say so.
            for (var index = 0; index < players.Count; index++)
            {
                var item = items[index];
                players[index].Contract = item.Values.Adapt<PlayerContract>();
                var unanswered = (item.Pending ?? []).Concat((IEnumerable<string>?)item.Errors?.Keys ?? []).ToList();
                players[index].ContractIncomplete = unanswered.Intersect(ContractConstants.SquadProperties.Except(ContractConstants.OptionalSquadProperties)).Any();
                players[index].ClubWageUnanswered = unanswered.Contains(ContractConstants.Wage);
            }
        }

        return (players, warnings, items);
    }

    private static List<string> PlayerPaths(
        IReadOnlyCollection<AttributeDefinition> attributes, bool includeAbility, bool includeStats,
        IReadOnlyCollection<PlayerStatGroup> statGroups, bool includeContracts)
    {
        var paths = new List<string>(GameConstants.PlayerBasics) { GameConstants.TrialIsValid, GameConstants.TrialEndDate, ContractConstants.LoanIsValid };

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

        if (includeStats)
        {
            paths.AddRange(GameConstants.PlayerSeasonStats);
        }

        paths.AddRange(PlayerStatConstants.PathsFor(statGroups));

        if (includeContracts)
        {
            paths.AddRange(ContractConstants.SquadProperties);
        }

        // Season numbers and the stat groups share some paths (minutes, appearances, xG).
        return paths.Distinct().ToList();
    }
}
