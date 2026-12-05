using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FootballManager.Tests;

/// <summary>
/// Pins what an MCP SDK upgrade could change without a compile error: the protocol version it negotiates and the
/// shape of tools/list. Runs the real McpServer over stdio; neither call reaches the API. After an intended change,
/// review the diff and regenerate the fixture with MCPFM_UPDATE_SNAPSHOTS=1.
/// </summary>
public class McpProtocolSnapshotTests
{
    private static readonly string FixturePath = Path.Combine(
        Path.GetDirectoryName(SourcePath())!, "Fixtures", "tools-list.json");

    [Theory]
    [InlineData("2025-06-18")]
    [InlineData("2025-11-25")]
    public async Task Initialize_negotiates_the_version_the_client_asks_for(string requested)
    {
        await using var server = McpStdioProcess.Start();

        var result = await server.RequestAsync(1, "initialize", new JsonObject
        {
            ["protocolVersion"] = requested,
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "snapshot-test", ["version"] = "1" },
        });

        Assert.Equal(requested, result["protocolVersion"]!.GetValue<string>());
    }

    [Fact]
    public async Task Tools_list_matches_the_checked_in_snapshot()
    {
        await using var server = McpStdioProcess.Start();
        await server.RequestAsync(1, "initialize", new JsonObject
        {
            ["protocolVersion"] = "2025-06-18",
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "snapshot-test", ["version"] = "1" },
        });
        await server.NotifyAsync("notifications/initialized");

        var result = await server.RequestAsync(2, "tools/list", new JsonObject());
        var actual = Summarize(result["tools"]!.AsArray());

        if (Environment.GetEnvironmentVariable("MCPFM_UPDATE_SNAPSHOTS") == "1")
        {
            File.WriteAllText(FixturePath, actual);
        }

        var expected = File.ReadAllText(FixturePath).ReplaceLineEndings("\n");
        Assert.True(expected == actual.ReplaceLineEndings("\n"),
            "tools/list changed. If intended, review the diff and rerun with MCPFM_UPDATE_SNAPSHOTS=1 to rewrite "
            + $"{FixturePath}.{Environment.NewLine}{actual}");
    }

    // Names, annotations, per-property type/required and whether there is an outputSchema (its content is pinned by
    // OutputSchemaContractTests) only: descriptions are prose and change for other reasons.
    private static string Summarize(JsonArray tools)
    {
        var summary = new JsonArray();
        foreach (var tool in tools.OrderBy(t => t!["name"]!.GetValue<string>(), StringComparer.Ordinal))
        {
            var schema = tool!["inputSchema"]!.AsObject();
            var properties = new JsonObject();
            if (schema["properties"] is JsonObject props)
            {
                foreach (var p in props.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    properties[p.Key] = TypeOf(p.Value!.AsObject());
                }
            }

            var required = new JsonArray();
            if (schema["required"] is JsonArray req)
            {
                foreach (var name in req.Select(r => r!.GetValue<string>()).Order(StringComparer.Ordinal))
                {
                    required.Add(name);
                }
            }

            var annotations = new JsonObject();
            if (tool["annotations"] is JsonObject ann)
            {
                foreach (var a in ann.OrderBy(a => a.Key, StringComparer.Ordinal))
                {
                    annotations[a.Key] = a.Value?.DeepClone();
                }
            }

            summary.Add(new JsonObject
            {
                ["name"] = tool["name"]!.GetValue<string>(),
                ["annotations"] = annotations,
                ["properties"] = properties,
                ["required"] = required,
                ["hasOutputSchema"] = tool["outputSchema"] is not null,
            });
        }

        return summary.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    private static string TypeOf(JsonObject property) => property["type"] switch
    {
        JsonArray types => string.Join("|", types.Select(t => t!.GetValue<string>())),
        JsonValue single => single.GetValue<string>(),
        _ => "(none)",
    };

    private static string SourcePath([CallerFilePath] string path = "") => path;

    private sealed class McpStdioProcess : IAsyncDisposable
    {
        private readonly Process _process;

        private McpStdioProcess(Process process) => _process = process;

        public static McpStdioProcess Start()
        {
            // Run the framework-dependent dll through the dotnet host rather than the apphost, so the test does not depend
            // on the platform's apphost name or on the executable bit surviving the copy into the test output.
            var dll = Path.Combine(AppContext.BaseDirectory, "mcp-server", "McpServer.dll");
            var info = new ProcessStartInfo(DotnetHost())
            {
                ArgumentList = { dll },
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
            };
            return new McpStdioProcess(Process.Start(info)!);
        }

        private static string DotnetHost()
        {
            // The dotnet CLI exports DOTNET_HOST_PATH to the processes it starts, including the test host.
            var host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
            if (!string.IsNullOrEmpty(host) && File.Exists(host))
            {
                return host;
            }

            var current = Environment.ProcessPath;
            return current is not null && Path.GetFileNameWithoutExtension(current) == "dotnet" ? current : "dotnet";
        }

        public async Task NotifyAsync(string method)
        {
            await _process.StandardInput.WriteLineAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method }.ToJsonString());
            await _process.StandardInput.FlushAsync();
        }

        public async Task<JsonNode> RequestAsync(int id, string method, JsonObject parameters)
        {
            var request = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters };
            await _process.StandardInput.WriteLineAsync(request.ToJsonString());
            await _process.StandardInput.FlushAsync();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            while (true)
            {
                var line = await _process.StandardOutput.ReadLineAsync(timeout.Token)
                    ?? throw new InvalidOperationException("McpServer closed stdout before answering.");
                var message = JsonNode.Parse(line)!;
                if (message["id"]?.GetValue<int>() == id)
                {
                    return message["result"] ?? throw new InvalidOperationException(line);
                }
            }
        }

        public ValueTask DisposeAsync()
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }

            _process.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
