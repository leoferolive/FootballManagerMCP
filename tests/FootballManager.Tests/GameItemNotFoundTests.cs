using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Finances;
using FootballManager.Infrastructure.Clients;
using McpServer.Tools;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>
/// #239: the game's 400 for a read whose selector matches nothing is "the game doesn't have it", answered with 422, not
/// the 503 of a game that isn't there. A write the game refuses stays a rejection, and the write check stays a failed read.
/// </summary>
public class GameItemNotFoundTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Reason = "No item of 'ScoutingInfo.RecruitmentFocusesList' has UniqueId '12'.";

    private sealed class Game(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }

    private static HttpResponseMessage Text(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body) };

    private static GameBridge Bridge(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(new Game(answer)) { BaseAddress = new Uri("http://localhost:5121") });
        return new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
    }

    [Fact]
    public async Task A_400_on_a_read_says_which_selector_the_game_doesnt_have()
    {
        var bridge = Bridge(_ => Text(HttpStatusCode.BadRequest, $"{Reason}\nat FootballManager.Plugin"));

        var thrown = await Assert.ThrowsAsync<GameItemNotFoundException>(
            () => bridge.GetJsonAsync<JsonNode>("/record?base=ScoutingInfo.RecruitmentFocusesList%5BUniqueId%3D12%5D&props=Name", default));

        Assert.Equal("ScoutingInfo.RecruitmentFocusesList[UniqueId=12]", thrown.Selector);
        Assert.Contains(Reason, thrown.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<GameUnavailableException>(thrown);
    }

    [Fact]
    public async Task A_5xx_on_a_read_is_still_an_unavailable_game()
    {
        var bridge = Bridge(_ => Text(HttpStatusCode.InternalServerError, "boom"));

        var thrown = await Assert.ThrowsAsync<GameUnavailableException>(() => bridge.GetJsonAsync<JsonNode>("/record?base=X", default));

        Assert.IsNotType<GameItemNotFoundException>(thrown);
    }

    [Fact]
    public async Task A_400_on_a_write_is_still_the_games_rejection_never_a_missing_item()
    {
        var bridge = Bridge(request => request.RequestUri!.AbsolutePath == "/write-check"
            ? Text(HttpStatusCode.OK, """{"allowed":true,"date":"2026-12-17"}""")
            : Text(HttpStatusCode.BadRequest, Reason));

        await Assert.ThrowsAsync<GameRejectedException>(() => bridge.WriteAsync<JsonNode>("/set?base=X&value=1", default));
    }

    [Fact]
    public async Task A_400_on_the_write_check_stays_a_failed_read_and_not_a_missing_item()
    {
        var bridge = Bridge(_ => Text(HttpStatusCode.BadRequest, "bad"));

        var thrown = await Assert.ThrowsAsync<GameUnavailableException>(() => bridge.WriteAsync<JsonNode>("/set?base=X&value=1", default));

        Assert.IsNotType<GameItemNotFoundException>(thrown);
    }

    [Fact]
    public void The_service_error_keeps_the_selector_only_for_a_missing_item()
    {
        var missing = GameUnavailableError.From(new GameItemNotFoundException("m", "X[UniqueId=1]"));
        var closed = GameUnavailableError.From(new GameUnavailableException("closed"));

        Assert.Equal("X[UniqueId=1]", Assert.IsType<GameItemNotFoundError>(missing).Selector);
        Assert.IsType<GameUnavailableError>(closed);
    }

    [Fact]
    public async Task The_endpoint_answers_a_missing_item_with_422_and_a_closed_game_with_503()
    {
        var service = Substitute.For<IFinancesService>();
        service.GetFinancesAsync(default).ReturnsForAnyArgs(
            Result.Fail<ClubFinances>(new GameItemNotFoundError(Reason, "ScoutingInfo.RecruitmentFocusesList[UniqueId=12]")),
            Result.Fail<ClubFinances>(new GameUnavailableError("closed")));

        using var custom = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(service)));
        using var client = custom.CreateClient();

        using var missing = await client.GetAsync("/api/v1/club/finances");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.StatusCode);
        var body = await missing.Content.ReadFromJsonAsync<JsonNode>();
        Assert.Equal("The game doesn't have the item asked for.", body!["title"]!.GetValue<string>());
        Assert.Contains(Reason, body["detail"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("isn't a game-unavailable situation", body["detail"]!.GetValue<string>(), StringComparison.Ordinal);

        using var closed = await client.GetAsync("/api/v1/club/finances");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, closed.StatusCode);
    }

    [Theory]
    [InlineData("A selector is an index or Property=value, got [x].")]
    [InlineData("No properties requested (props=Name,Age,...).")]
    [InlineData("Unknown record type 'Foo'. See /catalog?set=reference.")]
    [InlineData("'TeamList[UniqueId=1' : a selector follows a list's path and ends with ']', e.g. TeamList[UniqueId=1556].")]
    [InlineData("No root binding named 'Match'. See /bindings for the available ones.")]
    public async Task Any_other_400_on_a_read_is_a_query_the_game_doesnt_understand_not_a_missing_item(string reason)
    {
        var bridge = Bridge(_ => Text(HttpStatusCode.BadRequest, reason));

        var thrown = await Assert.ThrowsAsync<GameQueryNotUnderstoodException>(() => bridge.GetJsonAsync<JsonNode>("/record?base=X&props=Name", default));

        Assert.Equal("X", thrown.Selector);
        Assert.Contains("MCPFM asked something the game doesn't understand", thrown.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<GameUnavailableException>(thrown);
    }

    [Theory]
    [InlineData("'Club.Players' is empty: nothing has UniqueId '5'.")]
    [InlineData("'Club.Players' has 3 items; [7] must be 0 to 2.")]
    [InlineData("'Club.Players' has 3 items; index must be 0 to 2.")]
    public async Task The_plugins_other_missing_item_texts_are_a_missing_item(string reason)
    {
        var bridge = Bridge(_ => Text(HttpStatusCode.BadRequest, reason));

        await Assert.ThrowsAsync<GameItemNotFoundException>(() => bridge.GetJsonAsync<JsonNode>("/record?base=X", default));
    }

    [Theory]
    [InlineData("/list?list=Club.Players&props=Name", "Club.Players")]
    [InlineData("/get?root=Game&props=Date", "Game")]
    [InlineData("/enums", "/enums")]
    [InlineData("/list?root=R&list=L&base=B", "B")]
    public async Task The_selector_is_the_base_then_the_list_then_the_root_then_the_endpoint(string path, string expected)
    {
        var bridge = Bridge(_ => Text(HttpStatusCode.BadRequest, Reason));

        var thrown = await Assert.ThrowsAsync<GameItemNotFoundException>(() => bridge.GetJsonAsync<JsonNode>(path, default));

        Assert.Equal(expected, thrown.Selector);
    }

    [Fact]
    public async Task A_missing_item_while_the_game_processes_says_to_ask_again()
    {
        var bridge = Bridge(request => request.RequestUri!.AbsolutePath == "/get"
            ? Text(HttpStatusCode.OK, """{"values":{"ContinueState":"Processing"}}""".Replace("ContinueState", StatusConstantsState))
            : Text(HttpStatusCode.BadRequest, Reason));

        var thrown = await Assert.ThrowsAsync<GameItemNotFoundException>(() => bridge.GetJsonAsync<JsonNode>("/record?base=X", default));

        Assert.Contains("ask again when it is idle", thrown.Message, StringComparison.Ordinal);
    }

    private static readonly string StatusConstantsState = FootballManager.Infrastructure.Constants.StatusConstants.ContinueState;

    [Fact]
    public async Task The_endpoint_answers_a_query_the_game_didnt_understand_with_422_and_its_own_title()
    {
        var service = Substitute.For<IFinancesService>();
        service.GetFinancesAsync(default).ReturnsForAnyArgs(
            Result.Fail<ClubFinances>(new GameQueryNotUnderstoodError("MCPFM asked something the game doesn't understand at X: bad.", "X")));

        using var custom = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(service)));
        using var client = custom.CreateClient();

        using var response = await client.GetAsync("/api/v1/club/finances");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonNode>();
        Assert.Equal("The game didn't understand what MCPFM asked.", body!["title"]!.GetValue<string>());
        Assert.DoesNotContain("doesn't have the item", body["detail"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_tool_error_for_a_422_carries_the_title_and_detail()
    {
        var message = ProblemFormatter.Describe(HttpStatusCode.UnprocessableEntity,
            """{"title":"The game doesn't have the item asked for.","detail":"No item. This isn't a game-unavailable situation."}""");

        Assert.Equal("The game doesn't have the item asked for. No item. This isn't a game-unavailable situation.", message);
    }
}
