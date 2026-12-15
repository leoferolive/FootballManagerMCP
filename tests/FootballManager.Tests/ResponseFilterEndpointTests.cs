using System.Net;
using System.Text.Json;
using FluentResults;
using FootballManager.Application.Services;
using FootballManager.Domain.Matches;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>
/// The filter parameters of #13 at the HTTP edge (the real API in memory; the game is unreachable by design): binding and
/// validation answer before the game is asked, so these see no live data.
/// </summary>
public sealed class ResponseFilterEndpointTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/api/v1/tactics?slot=abc")]
    [InlineData("/api/v1/tactics?slot=4")]
    [InlineData("/api/v1/tactics?slot=0")]
    [InlineData("/api/v1/matches?last=abc")]
    [InlineData("/api/v1/matches?last=0")]
    [InlineData("/api/v1/matches?from=yesterday")]
    [InlineData("/api/v1/squad?playerIds=abc")]
    [InlineData("/api/v1/squad?positions=LB")]
    public async Task A_bad_filter_is_a_400(string path)
    {
        using var client = api.CreateClient();
        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/squad?playerIds=1&playerIds=2&positions=DL&positions=WBL")]
    [InlineData("/api/v1/tactics?slot=1&includeRoleOptions=false")]
    [InlineData("/api/v1/matches?last=5&competition=S%C3%A9rie%20B&from=2026-01-01&to=2026-02-01&includeUpcoming=false")]
    public async Task Well_formed_filters_bind_and_reach_the_game(string path)
    {
        using var client = api.CreateClient();
        using var response = await client.GetAsync(path);

        // Past validation the game is asked, and nothing listens: 503, not a binding error.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    private WebApplicationFactory<Program> WithServices(Action<IServiceCollection> services)
    {
        return api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services));
    }

    [Fact]
    public async Task Without_filters_the_answers_carry_none_of_the_new_fields()
    {
        var matches = Substitute.For<IMatchesService>();
        matches.GetMatchesAsync(default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(new SeasonMatches
        {
            TeamName = "Real Vilanova",
            Overall = new MatchRecord(),
            Home = new MatchRecord(),
            Away = new MatchRecord()
        }));
        var squad = Substitute.For<ISquadService>();
        squad.GetSquadAsync(default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(new Squad { TeamName = "Real Vilanova", Players = [new Player { Id = 1, Name = "A" }] }));
        var tactics = Substitute.For<ITacticsService>();
        tactics.GetTacticsAsync(default, default, default).ReturnsForAnyArgs(Result.Ok(new TeamTactics
        {
            TeamName = "Real Vilanova",
            Active = new ActiveTactic()
        }));

        using var factory = WithServices(services =>
        {
            services.AddSingleton(matches);
            services.AddSingleton(squad);
            services.AddSingleton(tactics);
        });
        using var client = factory.CreateClient();

        using var matchesJson = JsonDocument.Parse(await client.GetStringAsync("/api/v1/matches"));
        Assert.False(matchesJson.RootElement.TryGetProperty("filteredRecord", out _));

        using var squadJson = JsonDocument.Parse(await client.GetStringAsync("/api/v1/squad"));
        Assert.False(squadJson.RootElement.TryGetProperty("warnings", out _));

        using var tacticsJson = JsonDocument.Parse(await client.GetStringAsync("/api/v1/tactics"));
        Assert.True(tacticsJson.RootElement.TryGetProperty("active", out _));

        // The filters reach the services as sent, and repeated parameters arrive as lists.
        await client.GetStringAsync("/api/v1/squad?playerIds=1&playerIds=2&positions=DL&positions=WBL");
        await squad.Received(1).GetSquadAsync(
            false, false, false, Arg.Any<IReadOnlyCollection<string>?>(),
            Arg.Is<IReadOnlyCollection<int>?>(ids => ids!.SequenceEqual(new[] { 1, 2 })),
            Arg.Is<IReadOnlyCollection<string>?>(p => p!.SequenceEqual(new[] { "DL", "WBL" })),
            false, false, false, false, null, Arg.Any<CancellationToken>());
    }
}
