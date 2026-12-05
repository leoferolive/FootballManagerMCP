using System.Net;
using FootballManager.Api.Extensions;
using FootballManager.Infrastructure.Clients;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FootballManager.Tests;

/// <summary>
/// What keeps a web page from reaching the game through the API: only requests addressed to this machine are answered
/// (a page rebinding its own domain to 127.0.0.1 arrives with another Host), writes need the MCP server's header, and
/// the Swagger page is off unless asked for. These start the real API in memory; the game isn't involved, because
/// none of these requests gets as far as it.
/// </summary>
[Collection(GameGateCollection.Name)]
public sealed class ApiRequestFilterTests : IClassFixture<ApiFactory>, IClassFixture<ApiWithSwaggerFactory>
{
    private readonly ApiFactory _api;
    private readonly ApiWithSwaggerFactory _apiWithSwagger;

    public ApiRequestFilterTests(ApiFactory api, ApiWithSwaggerFactory apiWithSwagger)
    {
        _api = api;
        _apiWithSwagger = apiWithSwagger;
    }

    private static async Task<HttpStatusCode> Send(
        WebApplicationFactory<Program> factory, HttpMethod method, string path, string host, bool withClientHeader = false)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Host = host;
        if (withClientHeader)
        {
            request.Headers.Add(RequireMcpClientForWrites.HeaderName, RequireMcpClientForWrites.HeaderValue);
        }

        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    [Fact]
    public void TheTestApis_NeverPointAtTheRealGameOrSeq()
    {
        foreach (var factory in new ApiFactory[] { _api, _apiWithSwagger })
        {
            var configuration = factory.Services.GetRequiredService<IConfiguration>();

            Assert.Equal("http://127.0.0.1:1", configuration["InfrastructureSettings:GameBridgeBaseUrl"]);
            Assert.Equal("http://127.0.0.1:1", configuration["Seq:ServerUrl"]);
        }
    }

    [Theory]
    [InlineData("localhost:5120")]
    [InlineData("127.0.0.1:5120")]
    [InlineData("[::1]:5120")]
    [InlineData("localhost:8080")]
    public async Task Health_AnswersWhenAddressedToThisMachine(string host)
    {
        Assert.Equal(HttpStatusCode.OK, await Send(_api, HttpMethod.Get, "/health", host));
    }

    [Theory]
    [InlineData("evil.example:5120")]
    [InlineData("evil.example")]
    [InlineData("localhost.evil.example:5120")]
    [InlineData("192.168.0.10:5120")]
    public async Task Health_RefusesAnotherHost(string host)
    {
        Assert.Equal(HttpStatusCode.BadRequest, await Send(_api, HttpMethod.Get, "/health", host));
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Writes_WithoutTheClientHeader_AreRefused(string method)
    {
        var status = await Send(_api, new HttpMethod(method), "/api/v1/training", "localhost:5120");

        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task Writes_WithAWrongClientHeaderValue_AreRefused()
    {
        using var client = _api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/training");
        request.Headers.Host = "localhost:5120";
        request.Headers.Add(RequireMcpClientForWrites.HeaderName, "browser");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Writes_WithTheClientHeader_GetPastTheFilter()
    {
        // No body: the controller turns it down (415), past the filter and without reaching the game.
        var status = await Send(_api, HttpMethod.Post, "/api/v1/training", "localhost:5120", withClientHeader: true);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, status);
    }

    [Fact]
    public async Task Writes_FromAnotherHost_AreRefusedEvenWithTheClientHeader()
    {
        Assert.Equal(
            HttpStatusCode.BadRequest,
            await Send(_api, HttpMethod.Post, "/api/v1/training", "evil.example:5120", withClientHeader: true));
    }

    [Fact]
    public async Task Swagger_IsOffByDefault_EvenInDevelopment()
    {
        Assert.Equal(HttpStatusCode.NotFound, await Send(_api, HttpMethod.Get, "/swagger/v1/swagger.json", "localhost:5120"));
    }

    [Fact]
    public async Task Swagger_IsServedWhenEnabled_ToThisMachineOnly()
    {
        Assert.Equal(
            HttpStatusCode.OK,
            await Send(_apiWithSwagger, HttpMethod.Get, "/swagger/v1/swagger.json", "localhost:5120"));
        Assert.Equal(
            HttpStatusCode.BadRequest,
            await Send(_apiWithSwagger, HttpMethod.Get, "/swagger/v1/swagger.json", "evil.example:5120"));
    }

    // The bridge lives per request but the lost team has to outlive it, or the next request wouldn't know.
    [Fact]
    public void Every_request_scope_shares_one_state_of_the_users_team()
    {
        using var first = _api.Services.CreateScope();
        using var second = _api.Services.CreateScope();
        var firstBridge = first.ServiceProvider.GetRequiredService<GameBridge>();
        var secondBridge = second.ServiceProvider.GetRequiredService<GameBridge>();

        Assert.NotSame(firstBridge, secondBridge);
        Assert.Same(firstBridge.OwnTeamState, secondBridge.OwnTeamState);
        Assert.Same(_api.Services.GetRequiredService<OwnTeamState>(), firstBridge.OwnTeamState);
    }

    // The API's own HTTP JSON options (the real host's): enums by name, nothing sent for what is null.
    [Fact]
    public void A_players_foot_is_served_as_names_and_leaves_out_what_the_game_does_not_tell()
    {
        var options = _api.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
        var foot = new Api.Responses.Players.PlayerFootResponse
        {
            Preferred = Domain.Players.PreferredFoot.LeftOnly,
            Label = "Só Esquerdo",
            Left = 20
        };

        var json = System.Text.Json.JsonSerializer.Serialize(foot, options);

        Assert.Contains("\"preferred\":\"LeftOnly\"", json);
        Assert.DoesNotContain("right", json);
    }
}
