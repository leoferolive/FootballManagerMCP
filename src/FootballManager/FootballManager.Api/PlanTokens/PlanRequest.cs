using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace FootballManager.Api.PlanTokens;

/// <summary>
/// The normalized form of a write request, the same for a dry run and for its apply: the route values and the body as
/// JSON with every object's keys sorted, nulls left out (so a field left out equals one sent as null) and
/// <c>expectedPlayers</c> removed (it only belongs to the apply). <c>apply</c> and <c>planToken</c> are query
/// parameters, so they are never part of it. The result is a SHA-256 hash in hex.
/// </summary>
public static class PlanRequest
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly string[] ApplyOnly = ["expectedPlayers"];

    public static string Hash(object? body, params (string Name, object? Value)[] route)
    {
        var routeNode = new JsonObject();

        foreach (var (name, value) in route)
        {
            routeNode[name] = JsonSerializer.SerializeToNode(value, Json);
        }

        var bodyNode = body is null ? null : JsonSerializer.SerializeToNode(body, body.GetType(), Json);

        if (bodyNode is JsonObject bodyObject)
        {
            foreach (var name in ApplyOnly)
            {
                bodyObject.Remove(name);
            }
        }

        var canonical = Canonical(new JsonObject { ["route"] = routeNode, ["body"] = bodyNode })!.ToJsonString();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    /// <summary>A hash of any value's JSON, for fingerprinting the game state a plan read.</summary>
    public static string HashOf(object value)
    {
        var node = Canonical(JsonSerializer.SerializeToNode(value, value.GetType(), Json))!;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(node.ToJsonString()))).ToLowerInvariant();
    }

    private static JsonNode? Canonical(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                var sorted = new JsonObject();
                foreach (var property in obj.Where(p => p.Value is not null).OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    sorted[property.Key] = Canonical(property.Value);
                }

                return sorted;
            case JsonArray array:
                return new JsonArray(array.Select(Canonical).ToArray());
            default:
                return node?.DeepClone();
        }
    }
}
