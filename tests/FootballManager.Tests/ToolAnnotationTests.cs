using System.IO.Pipelines;
using System.Text.Json;
using McpServer.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace FootballManager.Tests;

/// <summary>
/// Every MCP tool must classify itself (read-only or not, destructive or additive, idempotent) so clients can
/// auto-allow reads and confirm writes. The checks run on what the server actually publishes in <c>tools/list</c>,
/// registered the way the real server does (<c>WithToolsFromAssembly</c>), so they cover whatever the SDK picks up,
/// instance and non-public methods included. They read the published hints, not the attribute properties: an unset
/// property reads as the same value as an explicit false, while the published hint tells "not declared" (null) apart.
/// A new tool without a classification fails here.
/// </summary>
public class ToolAnnotationTests
{
    private static async Task<IList<McpClientTool>> PublishedTools()
    {
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();
        var services = new ServiceCollection();
        services.AddMcpServer()
            .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream())
            .WithToolsFromAssembly(typeof(StatusTools).Assembly);
        await using var provider = services.BuildServiceProvider();
        var server = provider.GetRequiredService<ModelContextProtocol.Server.McpServer>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var serverTask = server.RunAsync(cts.Token);

        await using var client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()), cancellationToken: cts.Token);
        var tools = await client.ListToolsAsync(cancellationToken: cts.Token);

        await cts.CancelAsync();
        return tools;
    }

    [Fact]
    public async Task The_server_publishes_the_tools()
    {
        // Guards the test itself: a registration that published nothing would pass every check below vacuously.
        Assert.True((await PublishedTools()).Count >= 26);
    }

    [Fact]
    public async Task Every_published_tool_declares_its_classification()
    {
        var problems = new List<string>();
        foreach (var tool in await PublishedTools())
        {
            var name = tool.Name;
            var annotations = tool.ProtocolTool.Annotations;

            if (string.IsNullOrWhiteSpace(annotations?.Title ?? tool.ProtocolTool.Title))
            {
                problems.Add($"{name} has no Title.");
            }

            if (annotations?.ReadOnlyHint is null)
            {
                problems.Add($"{name} does not declare ReadOnly.");
                continue;
            }

            if (annotations.OpenWorldHint != false)
            {
                problems.Add($"{name} must declare OpenWorld = false.");
            }

            // Destructive and idempotent only mean something for a tool that changes things, and then both must be said.
            if (annotations.ReadOnlyHint == false && (annotations.DestructiveHint is null || annotations.IdempotentHint is null))
            {
                problems.Add($"{name} is not read-only but does not declare both Destructive and Idempotent.");
            }

            // The annotation holds for the whole tool, not per call: a tool that can write with apply=true is a writer.
            var hasApply = tool.ProtocolTool.InputSchema.TryGetProperty("properties", out var properties)
                           && properties.ValueKind == JsonValueKind.Object
                           && (properties.TryGetProperty("apply", out _) || properties.TryGetProperty("dryRun", out _));
            if (hasApply == annotations.ReadOnlyHint)
            {
                problems.Add($"{name}: a tool with an apply (or dryRun) parameter must not be read-only, and one without must be.");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public async Task Tools_list_carries_the_expected_hints()
    {
        var tools = (await PublishedTools()).ToDictionary(t => t.Name);

        var squad = tools["get_squad"].ProtocolTool.Annotations!;
        Assert.True(squad.ReadOnlyHint);
        Assert.False(squad.OpenWorldHint);

        var endTrials = tools["end_trials"].ProtocolTool.Annotations!;
        Assert.False(endTrials.ReadOnlyHint);
        Assert.True(endTrials.DestructiveHint);
        Assert.True(endTrials.IdempotentHint);

        var offerTrials = tools["offer_trials"].ProtocolTool.Annotations!;
        Assert.False(offerTrials.ReadOnlyHint);
        Assert.False(offerTrials.DestructiveHint);
        Assert.False(offerTrials.IdempotentHint);
        var setStatus = tools["set_transfer_status"].ProtocolTool.Annotations!;
        Assert.False(setStatus.ReadOnlyHint);
        Assert.True(setStatus.DestructiveHint);
        Assert.True(setStatus.IdempotentHint);

        var setPieces = tools["set_set_pieces"].ProtocolTool.Annotations!;
        Assert.False(setPieces.ReadOnlyHint);
        Assert.True(setPieces.DestructiveHint);
        Assert.False(setPieces.IdempotentHint);
    }
}
