using System.IO.Pipelines;
using System.Reflection;
using McpServer.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace FootballManager.Tests;

/// <summary>
/// Every MCP tool must classify itself (read-only or not, destructive or additive, idempotent) so clients can
/// auto-allow reads and confirm writes. The checks read the hints the SDK would publish, not the attribute
/// properties: an unset property reads as the same value as an explicit false, while the published hint tells
/// "not declared" (null) apart. A new tool without a classification fails here.
/// </summary>
public class ToolAnnotationTests
{
    private static IEnumerable<MethodInfo> ToolMethods() =>
        typeof(StatusTools).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(method => method.GetCustomAttribute<McpServerToolAttribute>() is not null);

    public static TheoryData<string> ToolNames()
    {
        var data = new TheoryData<string>();
        foreach (var method in ToolMethods())
        {
            data.Add(method.GetCustomAttribute<McpServerToolAttribute>()!.Name!);
        }

        return data;
    }

    private static McpServerTool Tool(string name) =>
        McpServerTool.Create(ToolMethods().Single(m => m.GetCustomAttribute<McpServerToolAttribute>()!.Name == name));

    [Fact]
    public void The_reflection_finds_the_tools()
    {
        // Guards the test itself: a refactor that hides the tools from the reflection would pass every theory vacuously.
        Assert.True(ToolMethods().Count() >= 26);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void Every_tool_declares_its_classification(string name)
    {
        var tool = Tool(name).ProtocolTool;
        var annotations = tool.Annotations;

        Assert.False(string.IsNullOrWhiteSpace(annotations?.Title ?? tool.Title), $"{name} has no Title.");
        Assert.NotNull(annotations?.ReadOnlyHint);
        Assert.Equal(false, annotations!.OpenWorldHint);

        // Destructive and idempotent only mean something for a tool that changes things, and then both must be said.
        if (annotations.ReadOnlyHint == false)
        {
            Assert.NotNull(annotations.DestructiveHint);
            Assert.NotNull(annotations.IdempotentHint);
        }
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void A_tool_with_an_apply_parameter_is_never_read_only(string name)
    {
        // The annotation holds for the whole tool, not per call: a tool that can write with apply=true is a writer.
        var method = ToolMethods().Single(m => m.GetCustomAttribute<McpServerToolAttribute>()!.Name == name);
        var hasApply = method.GetParameters().Any(p => p.Name == "apply");

        Assert.Equal(hasApply, Tool(name).ProtocolTool.Annotations!.ReadOnlyHint == false);
    }

    [Fact]
    public async Task Tools_list_carries_the_annotations_to_the_client()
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
        var tools = (await client.ListToolsAsync(cancellationToken: cts.Token)).ToDictionary(t => t.Name);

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

        await cts.CancelAsync();
    }
}
