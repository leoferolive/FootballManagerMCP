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
        bool includeContract = false,
        CancellationToken cancellationToken = default)
    {
        var human = await bridge.GetRecordAsync<BridgeHumanDto>(
            BridgeQuery.FromHuman().Props([GameConstants.TeamName]), cancellationToken);

        var statusKeys = vocabulary.StatusKeysAsync(cancellationToken);
        var squad = await bridge.GetSquadAsync<BridgePlayerDto>(
            PlayerPaths(attributes, includeAbility, includeStats, statGroups, includeContract), cancellationToken);

        var players = squad.Items
            .Select(p => p.Values)
            .ToList()
            .BuildAdapter()
            .AddParameters(MappingConfig.StatusKeysParameter, await statusKeys)
            .AddParameters(MappingConfig.StatGroupsParameter, statGroups)
            .AdaptToType<List<Player>>();

        // The season's numbers are read as the base of the stat groups' rates; they only go out when asked for.
        if (!includeStats)
        {
            players.ForEach(player => player.SeasonStats = null);
        }

        List<string>? warnings = null;

        if (includeContract)
        {
            // The game sends some values only once a screen asks for them (the wage needs the team's context): a path it
            // hadn't answered stays null, which reads as "doesn't apply", so say which players it happened for.
            var unanswered = new List<string>();

            for (var index = 0; index < players.Count; index++)
            {
                players[index].Contract = squad.Items[index].Values.Adapt<PlayerContract>();

                if (squad.Items[index].Pending?.Intersect(ContractConstants.SquadProperties).Any() == true)
                {
                    unanswered.Add(players[index].Name);
                }
            }

            if (unanswered.Count > 0)
            {
                warnings = [$"The game hadn't sent all of the contract for {string.Join(", ", unanswered)}: a missing value there is unknown, not zero. Ask again in a moment."];
            }
        }

        return new Squad
        {
            TeamName = human.Values.TeamName ?? string.Empty,
            Players = players,
            Warnings = warnings
        };
    }

    private static List<string> PlayerPaths(
        IReadOnlyCollection<AttributeDefinition> attributes, bool includeAbility, bool includeStats,
        IReadOnlyCollection<PlayerStatGroup> statGroups, bool includeContract)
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

        if (includeContract)
        {
            paths.AddRange(ContractConstants.SquadProperties);
        }

        // Season numbers and the stat groups share some paths (minutes, appearances, xG).
        return paths.Distinct().ToList();
    }
}
