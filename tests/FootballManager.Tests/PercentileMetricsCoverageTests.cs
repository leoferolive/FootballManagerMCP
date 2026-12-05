using System.Text.Json;
using FootballManager.Application.Services;
using FootballManager.Domain.Percentiles;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Tests;

public class PercentileMetricsCoverageTests
{
    // A player the game answered every path of every stat group for, as a plain number (the way Goals and Assists come).
    private static Player FullyPopulated()
    {
        var node = new System.Text.Json.Nodes.JsonObject { ["UniqueId"] = 1, ["Name"] = "Full" };

        foreach (var path in FootballManager.Infrastructure.Constants.PlayerStatConstants.PathsFor(Enum.GetValues<PlayerStatGroup>()))
        {
            node[path] = path == "Minutes" ? 2000 : 5;
        }

        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);

        return JsonSerializer.Deserialize<BridgePlayerDto>(node.ToJsonString())!
            .BuildAdapter(config)
            .AddParameters(MappingConfig.StatGroupsParameter, (IReadOnlyCollection<PlayerStatGroup>)Enum.GetValues<PlayerStatGroup>())
            .AdaptToType<Player>();
    }

    [Fact]
    public void Every_default_metric_and_composite_of_every_group_is_computable_from_a_fully_populated_player()
    {
        var player = FullyPopulated();
        var peer = new PeerPlayer(1, "Full", 1, "Alfa", [], null, 2000, player.StatGroups);
        var pool = new PeerPool("Liga", null, 1, [peer with { Groups = [PositionGroup.CB] }]);
        var missing = new List<string>();

        foreach (var group in Enum.GetValues<PositionGroup>())
        {
            foreach (var key in PercentileMetrics.DefaultsFor(group).Concat(PercentileMetrics.CompositesFor(group)))
            {
                var spec = PercentileMetrics.Resolve(key);

                if (spec is null || spec.Value(peer, pool) is null)
                {
                    missing.Add($"{group}.{key}");
                }
            }
        }

        Assert.Empty(missing);
    }
}
