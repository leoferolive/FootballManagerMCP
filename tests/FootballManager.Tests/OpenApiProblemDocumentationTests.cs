using System.Net;
using System.Text.Json;
using FootballManager.Api.Extensions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FootballManager.Tests;

/// <summary>
/// The error answers are ProblemDetails bodies, so the OpenAPI doc says so instead of listing empty 400/404 responses.
/// Same collection as the other API host tests: the API's request gate is static and shared.
/// </summary>
[Collection(GameGateCollection.Name)]
public sealed class OpenApiProblemDocumentationTests : IClassFixture<ApiWithSwaggerFactory>
{
    private readonly ApiWithSwaggerFactory _api;

    public OpenApiProblemDocumentationTests(ApiWithSwaggerFactory api) => _api = api;

    private async Task<JsonElement> GetDocAsync()
    {
        using var client = _api.CreateClient();
        using var response = await client.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return doc.RootElement.Clone();
    }

    [Theory]
    [InlineData("/api/v{version}/Matches/{date}", "get")]
    [InlineData("/api/v{version}/Squad", "get")]
    [InlineData("/api/v{version}/Tactics", "post")]
    public async Task ErrorResponses_AreProblemDetails(string path, string verb)
    {
        var doc = await GetDocAsync();
        var responses = doc.GetProperty("paths").GetProperty(path).GetProperty(verb).GetProperty("responses");

        foreach (var status in ProblemResponsesConvention.Statuses)
        {
            var content = responses.GetProperty(status.ToString()).GetProperty("content");
            var schema = content.GetProperty(ProblemResponsesConvention.ProblemContentType).GetProperty("schema");
            Assert.EndsWith("/ProblemDetails", schema.GetProperty("$ref").GetString());
        }
    }

    [Fact]
    public async Task EveryProblemReturningOperation_DocumentsNoEmptyErrorResponse()
    {
        var doc = await GetDocAsync();

        foreach (var path in doc.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                foreach (var response in operation.Value.GetProperty("responses").EnumerateObject())
                {
                    if (response.Name is "400" or "404")
                    {
                        Assert.True(
                            response.Value.TryGetProperty("content", out _),
                            $"{operation.Name} {path.Name} documents an empty {response.Name}");
                    }
                }
            }
        }
    }
}
