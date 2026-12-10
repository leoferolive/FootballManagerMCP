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

        var (players, warnings) = await ReadPlayersAsync(
            squad.Items, attributes, includeStats, statGroups, includeContracts, await statusKeys, "players of the squad", cancellationToken);

        return new Squad
        {
            TeamName = human.Values.TeamName ?? string.Empty,
            Players = players,
            Warnings = warnings.Count > 0 ? warnings : null
        };
    }

    // The club's players on loan elsewhere are a list of their own ("Club.PlayersOutOnLoan", as the scouting editor reads it),
    // read with the same paths as the squad's players plus the club the game lists each at.
    public async Task<List<Player>> GetLoanedOutAsync(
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
                .Props([.. PlayerPaths(attributes, includeAbility, includeStats, statGroups, includeContracts), ScoutingConstants.ClubName]),
            cancellationToken);

        var (players, _) = await ReadPlayersAsync(
            loaned.Items, attributes, includeStats, statGroups, includeContracts, await statusKeys, "players on loan", cancellationToken);

        var items = loaned.Items.ToDictionary(item => item.Values.Id ?? 0, item => item.Values);

        foreach (var player in players)
        {
            player.LoanClub = items.GetValueOrDefault(player.Id)?.ClubName is { Length: > 0 } club ? club : null;
        }

        return players;
    }

    private async Task<(List<Player> Players, List<string> Warnings)> ReadPlayersAsync(
        IReadOnlyList<BridgeRecordDto<BridgePlayerDto>> rows, IReadOnlyCollection<AttributeDefinition> attributes, bool includeStats,
        IReadOnlyCollection<PlayerStatGroup> statGroups, bool includeContracts, Dictionary<long, string> statusKeys,
        string what, CancellationToken cancellationToken)
    {
        var identity = await ListIdentity.RequireAsync(bridge, rows, what, tolerateSome: true, cancellationToken);
        var items = identity.Kept;
        var warnings = ListIdentity.Warnings([.. identity.Labelled.Cast<object>()], identity.Dropped, "player");

        var players = items
            .Select(p => p.Values)
            .ToList()
            .BuildAdapter()
            .AddParameters(MappingConfig.StatusKeysParameter, statusKeys)
            .AddParameters(MappingConfig.StatGroupsParameter, statGroups)
            .AdaptToType<List<Player>>();

        // The season's numbers are read as the base of the stat groups' rates; they only go out when asked for.
        if (!includeStats)
        {
            players.ForEach(player => player.SeasonStats = null);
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
                players[index].ContractIncomplete = unanswered.Intersect(ContractConstants.SquadProperties).Any();
                players[index].ClubWageUnanswered = unanswered.Contains(ContractConstants.Wage);
            }
        }

        return (players, warnings);
    }

    private static List<string> PlayerPaths(
        IReadOnlyCollection<AttributeDefinition> attributes, bool includeAbility, bool includeStats,
        IReadOnlyCollection<PlayerStatGroup> statGroups, bool includeContracts)
    {
        var paths = new List<string>(GameConstants.PlayerBasics) { GameConstants.TrialIsValid, GameConstants.TrialEndDate };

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
