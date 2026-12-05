using FootballManager.Api.Mappings;
using FootballManager.Api.Responses.Players;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Dtos.Competitions;
using Mapster;
using Mapster.Models;
using FootballManager.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace FootballManager.Tests;

public class MapsterSetupTests
{
    private static readonly TypeTuple InfrastructurePair = new(typeof(BridgeCompetitionDto), typeof(Domain.Competitions.CompetitionInfo));
    private static readonly TypeTuple ApiPair = new(typeof(Player), typeof(PlayerResponse));

    [Fact]
    public void Concurrent_callers_return_after_registration()
    {
        // Hammers Ensure from many threads and adapts right after it: every caller must see the finished maps.
        // Name null becomes "" only through the custom map (the convention map would leave null).
        Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 16 }, _ =>
        {
            MapsterSetup.Ensure();
            var competition = new BridgeCompetitionDto { Id = 1, Name = null }.Adapt<Domain.Competitions.CompetitionInfo>();

            Assert.Equal(string.Empty, competition.Name);
        });
    }

    [Fact]
    public void Ensure_registers_the_api_and_the_infrastructure_maps()
    {
        MapsterSetup.Ensure();

        var rules = TypeAdapterConfig.GlobalSettings.RuleMap;
        Assert.Contains(InfrastructurePair, rules.Keys);
        Assert.Contains(ApiPair, rules.Keys);
    }

    [Fact]
    public void The_infrastructure_services_register_their_own_maps()
    {
        var services = new ServiceCollection();
        services.AddInfrastructureServices(new Infrastructure.Settings.InfrastructureSettings { GameBridgeBaseUrl = "http://localhost:5121" });

        Assert.Contains(InfrastructurePair, TypeAdapterConfig.GlobalSettings.RuleMap.Keys);
    }
}
