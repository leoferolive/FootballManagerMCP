using System.Net.Http.Json;
using System.Text.Json;
using FluentResults;
using FootballManager.Api.Extensions;
using FootballManager.Application.Services;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Tactics.Editing;
using FootballManager.Domain.Training;
using FootballManager.Domain.Writes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>The four multi-step write responses carry <c>summary</c> first and <c>counts</c> on the wire, with the services faked.</summary>
public class StepSummaryEndpointTests
{
    private static async Task<JsonElement> PostAsync(Action<IServiceCollection> fake, string url, object body)
    {
        // These applies carry no plan token: the token's own tests are in PlanTokenEndpointTests.
        await using var factory = new ApiFactory().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("PlanTokens:Required", "false");
            builder.ConfigureTestServices(fake);
        });
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(RequireMcpClientForWrites.HeaderName, RequireMcpClientForWrites.HeaderValue);

        using var response = await client.PostAsJsonAsync(url, body);
        response.EnsureSuccessStatusCode();

        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    private static void AssertSummary(JsonElement root, string summary, int done, int failed, int unknown, int skipped, int notSent)
    {
        Assert.Equal("summary", root.EnumerateObject().First().Name);
        Assert.Equal(summary, root.GetProperty("summary").GetString());

        var counts = root.GetProperty("counts");
        Assert.Equal(
            (done, failed, unknown, skipped, notSent),
            (counts.GetProperty("done").GetInt32(), counts.GetProperty("failed").GetInt32(), counts.GetProperty("unknown").GetInt32(),
                counts.GetProperty("skipped").GetInt32(), counts.GetProperty("notSent").GetInt32()));
    }

    [Fact]
    public async Task Set_tactic_answers_with_the_summary_and_counts_first()
    {
        var service = Substitute.For<ITacticEditingService>();
        service.SetTacticAsync(default!, default, default).ReturnsForAnyArgs(Result.Ok(new TacticEdit
        {
            Slot = 2,
            Applied = true,
            Steps =
            [
                new TacticEditStep { Action = "Style", Status = EditStepStatus.Done },
                new TacticEditStep { Action = "Mentality", Status = EditStepStatus.Failed },
                new TacticEditStep { Action = "Formation", Status = EditStepStatus.Skipped }
            ]
        }));

        var root = await PostAsync(services => services.AddScoped(_ => service), "/api/v1/tactics?apply=true", new { slot = 2 });

        AssertSummary(root, "1 Done, 1 Failed, 1 Skipped", done: 1, failed: 1, unknown: 0, skipped: 1, notSent: 0);
        Assert.Equal(3, root.GetProperty("steps").GetArrayLength());
    }

    [Fact]
    public async Task Set_training_answers_with_the_summary_and_counts_first()
    {
        var service = Substitute.For<ITrainingService>();
        service.SetTrainingAsync(default!, default, default).ReturnsForAnyArgs(Result.Ok(new TrainingChanges
        {
            Applied = true,
            Sessions =
            [
                new SessionChange { Date = "2026-10-06", Slot = 0, Change = new OptionChange { Sent = true, Done = true } },
                new SessionChange { Date = "2026-10-06", Slot = 1, Change = new OptionChange { Sent = true, Done = false } }
            ]
        }));

        var root = await PostAsync(services => services.AddScoped(_ => service), "/api/v1/training?apply=true", new { });

        AssertSummary(root, "1 Done, 1 Unknown", done: 1, failed: 0, unknown: 1, skipped: 0, notSent: 0);
    }

    [Fact]
    public async Task Scout_team_answers_with_the_summary_and_counts_first()
    {
        var service = Substitute.For<IScoutingEditingService>();
        service.ScoutTeamAsync(default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(new TeamScoutingChange
        {
            Applied = true,
            TeamId = 1,
            TeamName = "A team",
            Players = [new PlayerScoutingChange { Applied = true, PlayerId = 10, PlayerName = "One", Choice = "x" }],
            Failed = 1,
            NotSent = 3
        }));

        var root = await PostAsync(services => services.AddScoped(_ => service), "/api/v1/scouting/teams/1/scout?apply=true", new { });

        AssertSummary(root, "1 Done, 1 Failed, 3 NotSent", done: 1, failed: 1, unknown: 0, skipped: 0, notSent: 3);
        Assert.False(root.GetProperty("players")[0].TryGetProperty("unconfirmed", out _));
    }

    [Fact]
    public async Task Offer_trials_answers_with_the_summary_and_counts_first()
    {
        var service = Substitute.For<ITrialsService>();
        service.OfferAsync(default!, default, default, default, default).ReturnsForAnyArgs(Result.Ok(new TrialChanges
        {
            Applied = true,
            Players = [new PlayerScoutingChange { Applied = true, Unconfirmed = true, PlayerId = 10, PlayerName = "One", Choice = "x" }]
        }));

        var root = await PostAsync(services => services.AddScoped(_ => service), "/api/v1/trials?apply=true", new { playerIds = new[] { 10 }, weeks = 1 });

        AssertSummary(root, "1 Unknown", done: 0, failed: 0, unknown: 1, skipped: 0, notSent: 0);
        Assert.True(root.GetProperty("players")[0].GetProperty("unconfirmed").GetBoolean());
    }
}
