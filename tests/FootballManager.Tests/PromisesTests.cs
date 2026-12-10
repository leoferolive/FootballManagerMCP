using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using FluentResults;
using FootballManager.Api.Mappings;
using FootballManager.Api.Responses.Promises;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Promises;
using FootballManager.Infrastructure.Clients;
using Mapster;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

// The manager's promises and the squad's concerns: the plugin's answers (the anonymised shapes read live, FM27 27.2.0)
// through the client, the service and the response.
public class PromisesTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static string Fixture(string name, [CallerFilePath] string path = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(path)!, "Fixtures", "Promises", name));

    private static readonly string Active = Fixture("promises-active.json");
    private static readonly string Squad = Fixture("squad-happiness.json");
    private const string Empty = """{"count":0,"items":[]}""";

    static PromisesTests()
    {
        MapsterSetup.Ensure();
    }

    // Active list, completed list and squad, as the game would answer each.
    private static string Answer(string path, string completed = Empty)
    {
        var query = Uri.UnescapeDataString(path);

        return query switch
        {
            _ when query.Contains("list=HumanActivePromisesMadeList", StringComparison.Ordinal) => Active,
            _ when query.Contains("list=HumanCompletedPromisesMadeList", StringComparison.Ordinal) => completed,
            _ when query.StartsWith("/squad?", StringComparison.Ordinal) => Squad,
            // What the bridge asks when a read fails, to say whether the game is busy: idle.
            _ when query.StartsWith("/get?root=continue", StringComparison.Ordinal) => """{"values":{"State":"Messages"}}""",
            _ => throw new InvalidOperationException(query)
        };
    }

    private static (PromisesBridgeClient Client, RouteHandler Handler) Client(Func<string, string>? answer = null, Func<string, HttpStatusCode>? status = null)
    {
        var handler = new RouteHandler(answer ?? (path => Answer(path)), status);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return (new PromisesBridgeClient(bridge), handler);
    }

    [Fact]
    public async Task A_promise_maps_recipient_deadline_progress_and_status()
    {
        var (client, handler) = Client();

        var report = await client.GetPromisesAsync(false, false);

        Assert.Equal(3, report.Promises.Count);
        var sale = report.Promises[1];
        Assert.Equal(19000001, sale.Recipient.Id);
        Assert.Equal("Jogador Um", sale.Recipient.Name);
        Assert.True(sale.Recipient.IsPlayer);
        Assert.Equal("Vender jogador", sale.Title);
        Assert.Equal("2028-08-13", sale.StartDate);
        Assert.Equal("2028-08-26", sale.EndDate);
        Assert.Equal(11, sale.DaysRemaining);
        Assert.Equal(21.4, sale.TimePassedPercent);
        Assert.Equal("11 dias", sale.TimeLeft);
        Assert.Contains("prometido", sale.Status, StringComparison.Ordinal);
        Assert.Equal(5, sale.ProgressFlag);
        Assert.Equal(1, sale.StatusIcon);
        Assert.True(sale.Active);
        Assert.Null(sale.Target);

        Assert.Contains(handler.Paths, path => Uri.UnescapeDataString(path).Contains("list=HumanActivePromisesMadeList", StringComparison.Ordinal));
        Assert.Contains(handler.Paths, path => path.Contains("contexts=true", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_promise_to_another_manager_is_not_a_player()
    {
        var (client, _) = Client();

        var promise = (await client.GetPromisesAsync(false, false)).Promises[0];

        Assert.False(promise.Recipient.IsPlayer);
        Assert.Equal("Mario Treinador", promise.Recipient.Name);
    }

    [Fact]
    public async Task A_target_is_read_when_the_promise_has_one_and_left_out_otherwise()
    {
        var (client, _) = Client();

        var promises = (await client.GetPromisesAsync(false, false)).Promises;

        var target = promises[2].Target!;
        Assert.Equal("Jogos como titular", target.Title);
        Assert.Equal("2 / 8", target.Progress);
        Assert.Equal(2, target.Current);
        Assert.Equal(8, target.Goal);
        Assert.Null(promises[0].Target);
    }

    [Fact]
    public async Task Pending_target_values_of_a_promise_without_target_are_no_warning()
    {
        var (client, _) = Client();

        var report = await client.GetPromisesAsync(false, false);

        Assert.Empty(report.Warnings);
    }

    [Fact]
    public async Task Only_the_active_list_is_read_unless_completed_ones_are_asked_for()
    {
        var (client, handler) = Client();

        await client.GetPromisesAsync(false, false);

        Assert.Single(handler.Paths);
        Assert.DoesNotContain(handler.Paths, path => path.Contains("Completed", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Paths, path => path.StartsWith("/squad", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Completed_promises_come_with_active_false()
    {
        var completed = Active;
        var (client, _) = Client(path => Answer(path, completed));

        var promises = (await client.GetPromisesAsync(true, false)).Promises;

        Assert.Equal(6, promises.Count);
        Assert.All(promises.Take(3), promise => Assert.True(promise.Active));
        Assert.All(promises.Skip(3), promise => Assert.False(promise.Active));
    }

    [Fact]
    public async Task Concerns_list_only_players_with_a_reason_or_a_non_neutral_area()
    {
        var (client, handler) = Client();

        var report = await client.GetPromisesAsync(false, true);

        Assert.True(report.ConcernsRead);
        Assert.Equal([19000011, 19000012, 19000015], report.Concerns.Select(concerns => concerns.Id));

        var worried = report.Concerns[0];
        Assert.Equal("Preocupado Souza", worried.Name);
        Assert.Equal(["(Questão Menor) Está insatisfeito com o actual tempo de jogo."], worried.Reasons);
        var area = Assert.Single(worried.Areas);
        Assert.Equal("playingTime", area.Area);
        Assert.Equal(1, area.Severity);
        Assert.Equal("Souza está preocupado com o tempo de jogo dele.", area.Description);

        var left = report.Concerns[1];
        Assert.Equal(["playingTime", "club"], left.Areas.Select(a => a.Area));
        Assert.Equal(5, left.Areas[0].Severity);

        // A reason makes the player listed, with every area the game doesn't rate neutral, even a content one: read the description.
        var supporter = report.Concerns[2];
        Assert.Single(supporter.Reasons);
        Assert.Equal(["playingTime", "club"], supporter.Areas.Select(a => a.Area));
        Assert.Equal(-3, supporter.Areas[1].Severity);
        Assert.Contains("contente", supporter.Areas[1].Description, StringComparison.Ordinal);
        Assert.Contains(handler.Paths, path => path.StartsWith("/squad?", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_player_whose_only_non_neutral_area_is_below_zero_is_not_listed()
    {
        var (client, _) = Client();

        var report = await client.GetPromisesAsync(false, true);

        // -4 "muito contente" (Teixeira) and -2 "insatisfeito" (Alves) have no reason and no positive level.
        Assert.DoesNotContain(report.Concerns, concerns => concerns.Id is 19000013 or 19000014);
    }

    [Fact]
    public async Task The_squad_is_read_with_the_area_subpaths_only()
    {
        var (client, handler) = Client();

        await client.GetPromisesAsync(false, true);

        var squad = Uri.UnescapeDataString(handler.Paths.Single(path => path.StartsWith("/squad?", StringComparison.Ordinal)));
        Assert.Contains("HappinessPlayingTime.Severity", squad, StringComparison.Ordinal);
        Assert.DoesNotContain("HappinessPlayingTime,", squad, StringComparison.Ordinal);
        Assert.DoesNotContain("HappinessTreatment,", squad, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_completed_list_the_game_cant_answer_keeps_the_active_promises_and_warns()
    {
        var (client, _) = Client(status: path => path.Contains("Completed", StringComparison.Ordinal) ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK);

        var report = await client.GetPromisesAsync(true, false);

        Assert.Equal(3, report.Promises.Count);
        Assert.Contains(report.Warnings, warning => warning.Contains("completed ones couldn't be read", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pending_target_values_count_as_unanswered_when_the_promise_has_a_target()
    {
        var (client, _) = Client(path => path.Contains("HumanActive", StringComparison.Ordinal)
            ? """{"count":1,"items":[{"values":{"HasTarget":true,"InteractionPromisePromiser.UniqueId":5},"pending":["InteractionPromiseRequiredTargetProgressString"]}]}"""
            : Answer(path));

        var report = await client.GetPromisesAsync(false, false);

        Assert.Contains(report.Warnings, warning => warning.Contains("unanswered in 1 promise", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_squad_the_game_cant_answer_keeps_the_promises_and_warns()
    {
        var (client, _) = Client(status: path => path.StartsWith("/squad", StringComparison.Ordinal) ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK);

        var report = await client.GetPromisesAsync(false, true);

        Assert.Equal(3, report.Promises.Count);
        Assert.False(report.ConcernsRead);
        Assert.Empty(report.Concerns);
        Assert.Contains(report.Warnings, warning => warning.Contains("concerns couldn't be read", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unanswered_happiness_values_warn_that_concerns_may_be_missing()
    {
        var (client, _) = Client(path => path.StartsWith("/squad", StringComparison.Ordinal)
            ? """{"count":1,"items":[{"values":{"UniqueId":5,"Name":"X"},"pending":["HappinessNegatives","HappinessClub"]}]}"""
            : Answer(path));

        var report = await client.GetPromisesAsync(false, true);

        Assert.True(report.ConcernsRead);
        Assert.Empty(report.Concerns);
        Assert.Contains(report.Warnings, warning => warning.Contains("unanswered for 1 player", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_promise_whose_values_the_game_didnt_answer_warns()
    {
        var (client, _) = Client(path => path.Contains("HumanActive", StringComparison.Ordinal)
            ? """{"count":1,"items":[{"values":{"InteractionPromisePromiser.UniqueId":5},"pending":["InteractionPromiseStatusText","InteractionPromiseRequiredTargetTitle"]}]}"""
            : Answer(path));

        var report = await client.GetPromisesAsync(false, false);

        Assert.Contains(report.Warnings, warning => warning.Contains("unanswered in 1 promise", StringComparison.Ordinal));
        Assert.Null(report.Promises[0].Status);
    }

    [Fact]
    public async Task Everything_is_read_with_gets_and_never_written()
    {
        var (client, handler) = Client();

        await client.GetPromisesAsync(true, true);

        Assert.Equal(3, handler.Paths.Count);
        Assert.All(handler.Requests, request => Assert.Equal(HttpMethod.Get, request.Method));
    }

    [Fact]
    public async Task A_closed_game_is_unavailable()
    {
        var game = Substitute.For<IPromisesGameClient>();
        game.GetPromisesAsync(default, default).ThrowsAsyncForAnyArgs(new GameUnavailableException("closed"));

        var result = await new PromisesService(game).GetPromisesAsync(false, true);

        Assert.IsType<GameUnavailableError>(result.Errors.Single());
    }

    [Fact]
    public async Task The_service_passes_the_options_on()
    {
        var game = Substitute.For<IPromisesGameClient>();
        game.GetPromisesAsync(default, default).ReturnsForAnyArgs(new PromiseReport());

        var report = (await new PromisesService(game).GetPromisesAsync(true, false)).Value;

        Assert.Empty(report.Promises);
        await game.Received(1).GetPromisesAsync(true, false, default);
    }

    [Fact]
    public async Task The_response_counts_promises_and_leaves_out_unread_concerns_and_empty_warnings()
    {
        var (client, _) = Client();
        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);

        var response = (await client.GetPromisesAsync(false, false)).Adapt<PromiseReportResponse>(config);

        Assert.Equal(3, response.Count);
        Assert.False(response.ConcernsRead);
        Assert.Null(response.Concerns);
        Assert.Null(response.Warnings);
        Assert.Equal("Jogos como titular", response.Promises[2].Target!.Title);

        var withConcerns = (await client.GetPromisesAsync(false, true)).Adapt<PromiseReportResponse>(config);

        Assert.True(withConcerns.ConcernsRead);
        Assert.Equal(3, withConcerns.Concerns!.Count);
    }

    [Fact]
    public async Task The_endpoint_answers_the_report_and_a_closed_game_is_a_503()
    {
        var service = Substitute.For<IPromisesService>();
        service.GetPromisesAsync(default, default).ReturnsForAnyArgs(
            Result.Ok(new PromiseReport { Promises = [new Promise { Title = "Vender jogador", Recipient = new PromiseRecipient { Id = 7, IsPlayer = true } }] }),
            Result.Fail<PromiseReport>(new GameUnavailableError("closed")));

        using var custom = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(service)));
        using var client = custom.CreateClient();

        var body = await client.GetFromJsonAsync<JsonNode>("/api/v1/club/promises");
        Assert.Equal(1, body!["count"]!.GetValue<int>());
        Assert.Equal("Vender jogador", body["promises"]![0]!["title"]!.GetValue<string>());
        Assert.True(body["promises"]![0]!["recipient"]!["isPlayer"]!.GetValue<bool>());

        using var closed = await client.GetAsync("/api/v1/club/promises");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, closed.StatusCode);
    }

    [Fact]
    public async Task The_endpoint_asks_for_concerns_by_default_and_not_for_completed_ones()
    {
        var service = Substitute.For<IPromisesService>();
        service.GetPromisesAsync(default, default).ReturnsForAnyArgs(Result.Ok(new PromiseReport()));

        using var custom = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(service)));
        using var client = custom.CreateClient();

        await client.GetAsync("/api/v1/club/promises");
        await client.GetAsync("/api/v1/club/promises?includeCompleted=true&includeConcerns=false");

        await service.Received(1).GetPromisesAsync(false, true, Arg.Any<CancellationToken>());
        await service.Received(1).GetPromisesAsync(true, false, Arg.Any<CancellationToken>());
    }
}
