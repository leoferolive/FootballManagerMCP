using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace McpServer;

/// <summary>
/// The structured output (outputSchema / structuredContent) of the read tools that have one. The tools themselves keep
/// returning the API's JSON as text; this layer, as SDK request filters, advertises the schema in tools/list and puts
/// the same JSON in structuredContent next to the text, so a client that ignores structuredContent loses nothing.
/// The schemas are the embedded <c>Schemas/&lt;tool name&gt;.json</c> files, generated from the API's response types
/// (this project doesn't reference the API); a test regenerates them and fails when they drift.
/// </summary>
public static class StructuredOutput
{
    private const string ResourcePrefix = "McpServer.Schemas.";

    private static readonly Lazy<IReadOnlyDictionary<string, JsonNode>> Loaded = new(LoadSchemas);

    /// <summary>The output schema of each tool that has one, by tool name.</summary>
    public static IReadOnlyDictionary<string, JsonNode> Schemas => Loaded.Value;

    public static IMcpServerBuilder WithStructuredOutput(this IMcpServerBuilder builder) =>
        builder.WithRequestFilters(filters =>
        {
            filters.AddListToolsFilter(next => async (context, cancellationToken) =>
            {
                var result = await next(context, cancellationToken);
                foreach (var tool in result.Tools)
                {
                    if (Schemas.TryGetValue(tool.Name, out var schema))
                    {
                        // Assigned on every listing: SDK 2.4.0 does allow McpServerTool.Create(..., new McpServerToolCreateOptions
                        // { UseStructuredContent, OutputSchema }) with WithTools(IEnumerable<McpServerTool>), but
                        // WithToolsFromAssembly takes no per-tool options, hence this list filter. The Tool instances are
                        // shared by every listing and call, so this stays set afterwards.
                        tool.OutputSchema = JsonSerializer.SerializeToElement(schema);
                    }
                }

                return result;
            });

            filters.AddCallToolFilter(next => async (context, cancellationToken) =>
            {
                var result = await next(context, cancellationToken);
                if (context.Params?.Name is { } name && Schemas.ContainsKey(name))
                {
                    AddStructuredContent(result);
                }

                return result;
            });
        });

    /// <summary>
    /// Sets StructuredContent from the text of a successful result when that text is a JSON object (replacing a non-object
    /// one the SDK put there). Errors (isError) and anything that is not an object stay text only, which the schema's clients accept for errors.
    /// </summary>
    public static void AddStructuredContent(CallToolResult result)
    {
        // An existing StructuredContent that is not an object is the SDK's own: once tools/list has set OutputSchema on the
        // (shared) registered Tool, the SDK wraps a string result as a JSON string there, which a client rejects against the
        // object schema. The text is the source of truth, so that is replaced; an object put there by something else is kept.
        if (result.IsError == true || result.StructuredContent is { ValueKind: JsonValueKind.Object } || result.Content.Count != 1
            || result.Content[0] is not TextContentBlock { Text: var text })
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            result.StructuredContent = document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            // Not JSON: the text is all there is, so drop a non-object StructuredContent the SDK may have set.
            result.StructuredContent = null;
        }
    }

    private static IReadOnlyDictionary<string, JsonNode> LoadSchemas()
    {
        var assembly = typeof(StructuredOutput).Assembly;
        var schemas = new Dictionary<string, JsonNode>();
        foreach (var resource in assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            var toolName = resource[ResourcePrefix.Length..^".json".Length];
            schemas[toolName] = JsonNode.Parse(stream)!;
        }

        return schemas;
    }
}
