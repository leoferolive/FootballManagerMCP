using FootballManager.Application.Interfaces;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Infrastructure.Clients;

// The Medical Centre's figures for the user's first team, in one squad read.
internal sealed class FitnessBridgeClient(GameBridge bridge) : IFitnessGameClient
{
    public async Task<SquadFitness> GetFitnessAsync(CancellationToken cancellationToken = default)
    {
        var human = bridge.GetRecordAsync<BridgeHumanDto>(BridgeQuery.FromHuman().Props([GameConstants.TeamName]), cancellationToken);
        var squad = bridge.GetSquadAsync<BridgeFitnessDto>(PreparationConstants.FitnessPaths, cancellationToken);
        await Task.WhenAll(human, squad);

        var result = new SquadFitness
        {
            TeamName = (await human).Values.TeamName ?? string.Empty,
            Players = (await squad).Items.Select(player => FitnessMapping.Player(player.Values)).ToList()
        };

        Warn(result, (await squad).Items);
        return result;
    }

    // A value the game left unanswered is missing, not "fit" or zero: said per player, by the property's path.
    internal static void Warn(SquadFitness result, List<BridgeRecordDto<BridgeFitnessDto>> items)
    {
        foreach (var path in PreparationConstants.FitnessPaths)
        {
            var names = items.Where(item => UnansweredReads.Paths(item).Contains(path)).Select(item => item.Values.Name ?? $"#{item.Values.Id}").ToList();

            if (names.Count > 0)
            {
                result.Warnings.Add($"The game left {path} unanswered for {string.Join(", ", names)}: it is missing, not empty or zero; ask again in a moment.");
            }
        }

        var injuredWithoutDetails = items.Where(item => FitnessMapping.InjuryDetailsMissing(item.Values)).Select(item => item.Values.Name ?? $"#{item.Values.Id}").ToList();

        if (injuredWithoutDetails.Count > 0)
        {
            result.Warnings.Add($"Injury details unanswered for {string.Join(", ", injuredWithoutDetails)}: the game flags them injured (isInjured true) but sent no injury; ask again in a moment.");
        }
    }
}
