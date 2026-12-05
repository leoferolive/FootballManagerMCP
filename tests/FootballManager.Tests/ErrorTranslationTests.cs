using System.Net;
using System.Text;
using McpServer;
using McpServer.Tools;
using ModelContextProtocol;

namespace FootballManager.Tests;

public class ErrorTranslationTests
{
    private static HttpResponseMessage Respond(HttpStatusCode status, string? body = null, string mediaType = "application/problem+json")
    {
        var response = new HttpResponseMessage(status);
        if (body is not null)
        {
            response.Content = new StringContent(body, Encoding.UTF8, mediaType);
        }

        return response;
    }

    private static async Task<string> ErrorOf(HttpResponseMessage response)
    {
        var exception = await Assert.ThrowsAsync<McpException>(() => response.ReadContentOrError());
        return exception.Message;
    }

    [Fact]
    public async Task A_successful_response_returns_its_body()
    {
        Assert.Equal("{\"a\":1}", await Respond(HttpStatusCode.OK, "{\"a\":1}", "application/json").ReadContentOrError());
    }

    [Fact]
    public async Task A_successful_empty_response_returns_an_empty_object()
    {
        Assert.Equal("{}", await Respond(HttpStatusCode.OK).ReadContentOrError());
    }

    [Fact]
    public async Task A_400_lists_the_validation_messages_per_field_without_type_or_trace_id()
    {
        var message = await ErrorOf(Respond(HttpStatusCode.BadRequest,
            """
            {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.",
             "status":400,"traceId":"00-abc-00","errors":{"position":["Unknown position 'XX'. Use one of GK, SW."],"role":["Bad role.","Worse role."]}}
            """));

        Assert.Equal("Invalid parameters - position: Unknown position 'XX'. Use one of GK, SW.; role: Bad role. Worse role.", message);
        Assert.DoesNotContain("traceId", message);
        Assert.DoesNotContain("tools.ietf.org", message);
    }

    [Fact]
    public async Task A_400_without_errors_falls_back_to_the_detail()
    {
        var message = await ErrorOf(Respond(HttpStatusCode.BadRequest, """{"title":"Bad.","detail":"Body must be JSON."}"""));

        Assert.Equal("Invalid parameters - Body must be JSON.", message);
    }

    [Fact]
    public async Task A_404_says_the_detail_from_the_API()
    {
        var message = await ErrorOf(Respond(HttpStatusCode.NotFound,
            """{"title":"Not Found","status":404,"detail":"No match was played on 1900-01-01. Use a date listed by get_matches."}"""));

        Assert.Equal("No match was played on 1900-01-01. Use a date listed by get_matches.", message);
    }

    [Fact]
    public async Task An_empty_404_still_explains_itself()
    {
        var message = await ErrorOf(Respond(HttpStatusCode.NotFound));

        Assert.Contains("404", message);
        Assert.DoesNotContain("{", message);
    }

    [Fact]
    public async Task A_503_gives_title_and_detail()
    {
        var message = await ErrorOf(Respond(HttpStatusCode.ServiceUnavailable,
            """{"title":"Football Manager isn't available.","detail":"No save is loaded."}"""));

        Assert.Equal("Football Manager isn't available. No save is loaded.", message);
    }

    [Fact]
    public async Task A_500_keeps_only_the_trace_id()
    {
        var message = await ErrorOf(Respond(HttpStatusCode.InternalServerError,
            """{"type":"x","title":"An error occurred while processing your request.","status":500,"traceId":"00-xyz-00"}"""));

        Assert.Equal("Internal error in the API (traceId 00-xyz-00); see the API log.", message);
    }

    [Fact]
    public async Task A_500_without_trace_id_still_points_to_the_log()
    {
        Assert.Equal("Internal error in the API; see the API log.", await ErrorOf(Respond(HttpStatusCode.InternalServerError, "{}")));
    }

    [Theory]
    [InlineData("plain text failure", "The API answered 502 BadGateway: plain text failure")]
    [InlineData("<html>oops</html>", "The API answered 502 BadGateway: <html>oops</html>")]
    [InlineData("{ not json", "The API answered 502 BadGateway: { not json")]
    [InlineData("[1,2]", "The API answered 502 BadGateway: [1,2]")]
    public async Task A_body_that_isnt_a_JSON_object_is_quoted_as_text(string body, string expected)
    {
        Assert.Equal(expected, await ErrorOf(Respond(HttpStatusCode.BadGateway, body, "text/plain")));
    }

    [Fact]
    public async Task A_long_text_body_is_cut()
    {
        var message = await ErrorOf(Respond(HttpStatusCode.BadGateway, new string('x', 5000), "text/plain"));

        Assert.True(message.Length < 600);
        Assert.EndsWith("...", message);
    }

    [Fact]
    public async Task The_handlers_503_reads_as_an_instruction_to_start_the_API()
    {
        using var invoker = new HttpMessageInvoker(new ApiUnreachableHandler { InnerHandler = new RefusingHandler() });
        using var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost:5120/api/v1/squad"), CancellationToken.None);

        var message = await ErrorOf(response);

        Assert.StartsWith("The Football Manager API isn't answering on http://localhost:5120.", message);
        Assert.Contains("docker compose up -d", message);
    }

    [Fact]
    public async Task A_client_timeout_says_so_and_warns_about_partial_writes()
    {
        using var client = new HttpClient(new ApiUnreachableHandler
        {
            InnerHandler = new TimeoutHandler(),
            WriteTimeoutOverride = TimeSpan.FromMilliseconds(50)
        })
        {
            BaseAddress = new Uri("http://localhost:5120"),
            Timeout = Timeout.InfiniteTimeSpan
        };

        using var response = await client.PostAsync("/api/v1/tactics", new StringContent("{}"));

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        var message = await ErrorOf(response);
        Assert.Contains("didn't answer within 0.05 seconds", message);
        Assert.Contains("get_tactics", message);
    }

    [Fact]
    public async Task A_long_text_body_is_not_cut_in_the_middle_of_a_surrogate_pair()
    {
        // The emoji's high surrogate lands on the last kept character.
        var body = new string('x', 499) + "😀" + new string('y', 100);

        var message = await ErrorOf(Respond(HttpStatusCode.BadGateway, body, "text/plain"));

        Assert.DoesNotContain(message, char.IsHighSurrogate);
        Assert.EndsWith("x...", message);
    }

    [Fact]
    public async Task A_bare_404_hints_that_the_API_may_be_older_than_the_MCP_server()
    {
        var message = await ErrorOf(Respond(HttpStatusCode.NotFound));

        Assert.Contains("older than this MCP server", message);
    }

    [Fact]
    public async Task A_refused_write_warns_that_it_may_have_been_applied_in_part()
    {
        using var invoker = new HttpMessageInvoker(new ApiUnreachableHandler { InnerHandler = new RefusingHandler() });
        using var write = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Post, "http://localhost:5120/api/v1/tactics"), CancellationToken.None);
        using var read = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost:5120/api/v1/tactics"), CancellationToken.None);

        Assert.Contains("applied part of it", await ErrorOf(write));
        Assert.DoesNotContain("applied part of it", await ErrorOf(read));
    }
}
