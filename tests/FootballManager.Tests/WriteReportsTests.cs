using System.IO.Pipelines;
using System.Net;
using System.Text;
using McpServer.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace FootballManager.Tests;

/// <summary>
/// What a multi-step write tool shows the client when some steps didn't go through, end to end over an in-memory
/// transport: a partial write stays a success headed by "Partially applied:", steps whose outcome isn't known are a
/// success headed by "Not confirmed:", and a write where nothing was done (or a plan that can't be applied) is an error.
/// </summary>
public class WriteReportsTests
{
    private static string Body(int planned = 0, int done = 0, int failed = 0, int unknown = 0, int skipped = 0, bool applied = true, string summary = "S")
    {
        return $$"""{"summary":"{{summary}}","counts":{"planned":{{planned}},"done":{{done}},"failed":{{failed}},"unknown":{{unknown}},"skipped":{{skipped}},"notSent":0},"applied":{{(applied ? "true" : "false")}},"steps":[]}""";
    }

    private static Task<string> Report(string body)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        return response.ReadWriteReportOrError("get_tactics");
    }

    private static async Task<CallToolResult> Call(string body)
    {
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();
        var services = new ServiceCollection();
        services.AddMcpServer()
            .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream())
            .WithTools([McpServerTool.Create(() => Report(body), new McpServerToolCreateOptions { Name = "write" })]);
        await using var provider = services.BuildServiceProvider();
        var server = provider.GetRequiredService<ModelContextProtocol.Server.McpServer>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var serverTask = server.RunAsync(cts.Token);

        await using var client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()), cancellationToken: cts.Token);
        var result = await client.CallToolAsync("write", cancellationToken: cts.Token);

        await cts.CancelAsync();
        return result;
    }

    private static string Text(CallToolResult result) => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    [Fact]
    public async Task A_partial_write_is_a_success_whose_text_starts_with_the_partially_applied_line()
    {
        var body = Body(done: 1, failed: 1, skipped: 1, summary: "1 Done, 1 Failed, 1 Skipped");

        var result = await Call(body);

        Assert.NotEqual(true, result.IsError);
        var text = Text(result);
        Assert.StartsWith("Partially applied: 1 Done, 1 Failed, 1 Skipped.", text.Split('\n')[0]);
        Assert.Contains(body, text);
    }

    [Fact]
    public async Task A_write_where_nothing_was_done_is_an_error_with_the_whole_report()
    {
        var body = Body(failed: 1, skipped: 2, summary: "1 Failed, 2 Skipped");

        var result = await Call(body);

        Assert.True(result.IsError);
        var text = Text(result);
        Assert.Contains("Nothing was applied: 1 Failed, 2 Skipped.", text);
        Assert.Contains(body, text);
    }

    [Fact]
    public async Task A_dry_run_whose_plan_cant_be_applied_is_an_error_that_says_so()
    {
        var body = Body(planned: 1, failed: 1, skipped: 2, applied: false, summary: "1 Planned, 1 Failed, 2 Skipped");

        var result = await Call(body);

        Assert.True(result.IsError);
        var text = Text(result);
        Assert.Contains("The plan can't be applied: 1 Planned, 1 Failed, 2 Skipped.", text);
        Assert.DoesNotContain("Nothing was applied", text);
        Assert.Contains(body, text);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public async Task Steps_the_game_didnt_confirm_are_never_an_error_and_say_to_check_the_game(int done, int failed)
    {
        var body = Body(done: done, failed: failed, unknown: 1, summary: "mixed");

        var result = await Call(body);

        Assert.NotEqual(true, result.IsError);
        var text = Text(result);
        Assert.StartsWith("Not confirmed: mixed.", text);
        Assert.Contains("check with get_tactics", text.Split('\n')[0]);
        Assert.Contains(body, text);
    }

    [Theory]
    [InlineData("3 Done")]
    [InlineData("3 Planned")]
    public async Task A_write_without_failed_or_unknown_steps_is_returned_as_it_came(string summary)
    {
        var body = Body(done: 3, applied: summary == "3 Done", summary: summary);

        Assert.Equal(body, await Report(body));

        var result = await Call(body);
        Assert.NotEqual(true, result.IsError);
        Assert.Equal(body, Text(result));
    }

    [Theory]
    [InlineData("""{"applied":true,"steps":[]}""")]
    [InlineData("""{"counts":"x","applied":true}""")]
    [InlineData("not json")]
    public async Task A_body_without_counts_is_returned_as_it_came(string body)
    {
        Assert.Equal(body, await Report(body));
    }

    [Fact]
    public async Task Counts_without_a_summary_get_one_built_from_the_numbers()
    {
        const string body = """{"counts":{"done":2,"failed":1,"unknown":"x","skipped":4},"applied":true}""";

        var exception = await Record.ExceptionAsync(() => Report("""{"counts":{"done":0,"failed":2,"skipped":4},"applied":true}"""));
        var partial = await Report(body);

        Assert.Contains("Nothing was applied: 2 Failed, 4 Skipped.", exception!.Message);
        Assert.StartsWith("Partially applied: 2 Done, 1 Failed, 4 Skipped.", partial);
    }

    [Fact]
    public async Task An_API_error_is_still_translated()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("""{"detail":"No such player."}""", Encoding.UTF8, "application/problem+json")
        };

        var exception = await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => response.ReadWriteReportOrError("get_tactics"));

        Assert.Equal("No such player.", exception.Message);
    }
}
