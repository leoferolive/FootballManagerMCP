using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace FootballManager.Tests;

/// <summary>
/// What keeps a web page from reaching the game through the API: only requests addressed to this machine are answered
/// (a page rebinding its own domain to 127.0.0.1 arrives with another Host), writes need the MCP server's header, and
/// the Swagger page is off unless asked for. These start the real API in memory; the game isn't involved, because
/// none of these requests gets as far as it.
/// </summary>
public sealed class ApiRequestFilterTests : IClassFixture<ApiRequestFilterTests.Api>, IClassFixture<ApiRequestFilterTests.ApiWithSwagger>
{
    /// <summary>The API as it starts by default (Swagger off).</summary>
    public sealed class Api : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment(Environments.Development);
    }

    /// <summary>The API started with Swagger:Enabled=true.</summary>
    public sealed class ApiWithSwagger : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(Environments.Development);
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { ["Swagger:Enabled"] = "true" }));
        }
    }

    private readonly Api _api;
    private readonly ApiWithSwagger _apiWithSwagger;

    public ApiRequestFilterTests(Api api, ApiWithSwagger apiWithSwagger)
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
            request.Headers.Add("X-MCPFM-Client", "mcp");
        }

        using var response = await client.SendAsync(request);
        return response.StatusCode;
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
        request.Headers.Add("X-MCPFM-Client", "browser");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Writes_WithTheClientHeader_GetPastTheFilter()
    {
        // No body: the controller turns it down (415), past the filter and without reaching the game.
        var status = await Send(_api, HttpMethod.Post, "/api/v1/training", "localhost:5120", withClientHeader: true);

        Assert.NotEqual(HttpStatusCode.Forbidden, status);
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
}
