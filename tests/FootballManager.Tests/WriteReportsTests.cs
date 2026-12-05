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
/// What a multi-step write tool shows the client when some steps failed, end to end over an in-memory transport: a
/// partial write stays a success headed by "Partially applied:", a write where nothing was done is an error.
/// </summary>
public class WriteReportsTests
{
    private const string Partial =
        """{"summary":"1 Done, 1 Failed, 1 Skipped","counts":{"planned":0,"done":1,"failed":1,"skipped":1},"applied":true,"steps":[]}""";

    private const string NothingDone =
        """{"summary":"1 Failed, 2 Skipped","counts":{"planned":0,"done":0,"failed":1,"skipped":2},"applied":true,"steps":[]}""";

    private const string Whole =
        """{"summary":"3 Done","counts":{"planned":0,"done":3,"failed":0,"skipped":0},"applied":true,"steps":[]}""";

    private const string DryRun =
        """{"summary":"3 Planned","counts":{"planned":3,"done":0,"failed":0,"skipped":0},"applied":false,"steps":[]}""";

    private static Task<string> Report(string body)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        return response.ReadWriteReportOrError();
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
        var result = await Call(Partial);

        Assert.NotEqual(true, result.IsError);
        var text = Text(result);
        Assert.StartsWith("Partially applied: 1 Done, 1 Failed, 1 Skipped.", text.Split('\n')[0]);
        Assert.Contains(Partial, text);
    }

    [Fact]
    public async Task A_write_where_nothing_was_done_is_an_error_with_the_whole_report()
    {
        var result = await Call(NothingDone);

        Assert.True(result.IsError);
        var text = Text(result);
        Assert.Contains("Nothing was applied: 1 Failed, 2 Skipped.", text);
        Assert.Contains(NothingDone, text);
    }

    [Theory]
    [InlineData(Whole)]
    [InlineData(DryRun)]
    [InlineData("""{"applied":true,"steps":[]}""")]
    [InlineData("not json")]
    public async Task A_write_without_failed_steps_is_returned_as_it_came(string body)
    {
        Assert.Equal(body, await Report(body));

        var result = await Call(body);
        Assert.NotEqual(true, result.IsError);
        Assert.Equal(body, Text(result));
    }

    [Fact]
    public async Task An_API_error_is_still_translated()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("""{"detail":"No such player."}""", Encoding.UTF8, "application/problem+json")
        };

        var exception = await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => response.ReadWriteReportOrError());

        Assert.Equal("No such player.", exception.Message);
    }
}
