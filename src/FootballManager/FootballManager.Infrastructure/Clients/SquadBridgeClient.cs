using FootballManager.Application.Interfaces;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Players;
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
