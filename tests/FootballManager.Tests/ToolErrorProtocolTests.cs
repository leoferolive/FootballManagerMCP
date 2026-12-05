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
/// Pins what the SDK does with the <c>McpException</c> the tools throw, end to end over an in-memory transport:
/// the client must see <c>isError: true</c> and the message. Guards an SDK upgrade.
/// </summary>
public class ToolErrorProtocolTests
{
    private static async Task<string> BadRequestTool()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"title":"x","errors":{"position":["Unknown position 'XX'."]}}""", Encoding.UTF8, "application/problem+json")
        };

        return await response.ReadContentOrError();
    }

    [Fact]
    public async Task A_tool_that_hits_an_API_error_returns_isError_with_the_message()
    {
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();
        var services = new ServiceCollection();
        services.AddMcpServer()
            .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream())
            .WithTools([McpServerTool.Create(BadRequestTool, new McpServerToolCreateOptions { Name = "bad_request" })]);
        await using var provider = services.BuildServiceProvider();
        var server = provider.GetRequiredService<ModelContextProtocol.Server.McpServer>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var serverTask = server.RunAsync(cts.Token);

        await using var client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()), cancellationToken: cts.Token);
        var result = await client.CallToolAsync("bad_request", cancellationToken: cts.Token);

        Assert.True(result.IsError);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.Contains("Invalid parameters - position: Unknown position 'XX'.", text);

        await cts.CancelAsync();
    }
}
