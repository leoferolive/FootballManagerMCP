using System.Collections;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using FluentResults;
using FootballManager.Api.Responses.Common;
using FootballManager.Api.Responses.Matches;
using FootballManager.Api.Responses.Percentiles;
using FootballManager.Api.Responses.Players;
using FootballManager.Api.Responses.Status;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using McpServer;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>
/// The output schemas embedded in McpServer (src/McpServer/Schemas/&lt;tool&gt;.json) are generated from the API's
/// response types, which McpServer doesn't reference. These tests keep the two in step: the files must equal what the
/// types generate (regenerate with MCPFM_UPDATE_SNAPSHOTS=1 after an intended change to a response), and what the API
/// serializes for those types must validate against them.
/// </summary>
public class OutputSchemaContractTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // The tools with structured output and the API type each one's body deserializes to.
    internal static readonly IReadOnlyDictionary<string, Type> ResponseTypes = new Dictionary<string, Type>
    {
        ["get_game_status"] = typeof(GameStatusResponse),
        ["get_squad"] = typeof(SquadResponse),
        ["get_matches"] = typeof(SeasonMatchesResponse),
        ["get_match"] = typeof(MatchDetailResponse),
        ["get_player_percentiles"] = typeof(PercentileReportResponse),
    };

    // The API's own serializer settings (Program.cs): web defaults, enums by name, nulls left out.
    // Numbers are Strict here (the web defaults also read them from strings, which the exporter would turn into
    // "type": ["string","integer"] plus a pattern); the API writes them as plain JSON numbers either way.
    private static readonly JsonSerializerOptions ApiOptions = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // The same, with the rating converter the API registers: what a client that asked for numericRatings=true receives.
    private static readonly JsonSerializerOptions NumericOptions = new(ApiOptions) { Converters = { new RatingResponseConverter() } };

    private static readonly string SchemasDirectory = Path.Combine(
        Path.GetDirectoryName(SourcePath())!, "..", "..", "src", "McpServer", "Schemas");

    [Fact]
    public void Every_embedded_schema_belongs_to_a_known_tool_and_the_reverse()
    {
        Assert.Equal(ResponseTypes.Keys.Order(), StructuredOutput.Schemas.Keys.Order());
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public void The_embedded_schema_is_what_the_response_type_generates(string tool)
    {
        var generated = Generate(ResponseTypes[tool]);
        var path = Path.GetFullPath(Path.Combine(SchemasDirectory, tool + ".json"));

        if (Environment.GetEnvironmentVariable("MCPFM_UPDATE_SNAPSHOTS") == "1")
        {
            File.WriteAllText(path, generated);
        }

        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(generated), StructuredOutput.Schemas[tool]),
            $"{tool}: the response type changed. Review the diff and rerun with MCPFM_UPDATE_SNAPSHOTS=1 to rewrite {path}.");
        Assert.Equal("object", StructuredOutput.Schemas[tool]["type"]!.GetValue<string>());
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public void A_fully_populated_response_validates_against_the_schema(string tool)
    {
        using var numeric = RatingFormat.Use(true);
        var sample = JsonSerializer.SerializeToNode(Populate(ResponseTypes[tool], depth: 0), NumericOptions)!;

        var errors = new List<string>();
        Validate(sample, StructuredOutput.Schemas[tool], StructuredOutput.Schemas[tool], "$", errors);
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public async Task What_the_API_answers_for_status_validates_against_the_schema()
    {
        using var client = factory.CreateClient();
        var body = await client.GetFromJsonAsync<JsonNode>("/api/v1/status");

        var errors = new List<string>();
        Validate(body!, StructuredOutput.Schemas["get_game_status"], StructuredOutput.Schemas["get_game_status"], "$", errors);
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public async Task What_the_API_answers_for_a_squad_with_a_masked_attribute_validates_against_the_schema()
    {
        var squad = Substitute.For<ISquadService>();
        squad.GetSquadAsync(default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(new Squad
        {
            TeamName = "Real Vilanova",
            Players =
            [
                new Player
                {
                    Id = 1,
                    Name = "A",
                    Attributes =
                    [
                        new PlayerAttribute { Name = "Finishing", Category = AttributeCategory.Technical, Min = 12, Max = 12 },
                        new PlayerAttribute { Name = "Passing", Category = AttributeCategory.Technical, Min = 11, Max = 14 },
                        new PlayerAttribute { Name = "Consistency", Category = AttributeCategory.Hidden },
                    ],
                },
            ],
        }));

        using var custom = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(squad)));
        using var client = custom.CreateClient();
        var text = await client.GetStringAsync("/api/v1/squad?includeAttributes=true&numericRatings=true");
        var body = JsonNode.Parse(text)!;

        // The masked attribute is on the wire as a null, which only the nullable value type of the schema accepts; an exact
        // one is a number and a range a {min, max} object.
        Assert.Contains("\"Consistency\":null", text);
        Assert.Contains("\"Finishing\":12", text);
        Assert.Contains("\"Passing\":{\"min\":11,\"max\":14}", text);
        var errors = new List<string>();
        Validate(body, StructuredOutput.Schemas["get_squad"], StructuredOutput.Schemas["get_squad"], "$", errors);
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    public static TheoryData<string> Tools() => new(ResponseTypes.Keys.Order(StringComparer.Ordinal));

    private static string Generate(Type type)
    {
        // Reference types are non-null unless declared nullable (the exporter would otherwise allow null in every list
        // and object), and the root is always an object: MCP asks for that of an output schema.
        var schema = JsonSchemaExporter.GetJsonSchemaAsNode(ApiOptions, type, new JsonSchemaExporterOptions
        {
            TreatNullObliviousAsNonNullable = true,
            TransformSchemaNode = (context, node) =>
            {
                // A rating has a converter, which the exporter can't describe: in numeric mode (what the MCP server asks for) it is
                // a number, or {min, max} for a range. Nullable where the property is (a masked value).
                if (context.TypeInfo.Type == typeof(RatingResponse))
                {
                    return RatingSchema(node);
                }

                // The exporter can't see nullability of generic arguments (Dictionary<string, string?>, List<int?>):
                // read it from the declaring property and allow null in the matching spot of the schema.
                if (context.PropertyInfo?.AttributeProvider is PropertyInfo property && node is JsonObject)
                {
                    ApplyGenericNullability(node, new NullabilityInfoContext().Create(property));
                }

                return node;
            },
        });
        schema["type"] = "object";
        return schema.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).ReplaceLineEndings("\n") + "\n";
    }

    /// <summary>The schema of a <see cref="RatingResponse"/> as numericRatings=true writes it; null is allowed when the exporter's node allowed it.</summary>
    internal static JsonNode RatingSchema(JsonNode original)
    {
        var nullable = original is JsonObject { } o && o["type"] is { } t
            && (t is JsonArray a ? a.Any(x => x!.GetValue<string>() == "null") : t.GetValue<string>() == "null");
        var types = new JsonArray("integer", "object");
        if (nullable)
        {
            types.Add("null");
        }

        return new JsonObject
        {
            ["type"] = types,
            ["properties"] = new JsonObject
            {
                ["min"] = new JsonObject { ["type"] = "integer" },
                ["max"] = new JsonObject { ["type"] = "integer" },
            },
            ["required"] = new JsonArray("min", "max"),
            ["additionalProperties"] = false,
        };
    }

    private static void ApplyGenericNullability(JsonNode node, NullabilityInfo info)
    {
        if (node is not JsonObject schema)
        {
            return;
        }

        var arguments = info.GenericTypeArguments;
        JsonNode? child = null;
        NullabilityInfo? childInfo = null;
        if (schema["additionalProperties"] is JsonObject values && arguments.Length == 2)
        {
            child = values;
            childInfo = arguments[1];
        }
        else if (schema["items"] is JsonObject items)
        {
            child = items;
            childInfo = info.ElementType ?? (arguments.Length == 1 ? arguments[0] : null);
        }

        if (child is not JsonObject childSchema || childInfo is null)
        {
            return;
        }

        // Only children that declare a "type" are handled; a $ref or anyOf child is skipped.
        if (childInfo.ReadState == NullabilityState.Nullable && childSchema["type"] is { } type)
        {
            var types = type is JsonArray array ? array.Select(t => t!.GetValue<string>()).ToList() : [type.GetValue<string>()];
            if (!types.Contains("null"))
            {
                types.Add("null");
                childSchema["type"] = new JsonArray(types.Select(t => (JsonNode)t).ToArray());
            }
        }

        ApplyGenericNullability(childSchema, childInfo);
    }

    // A value for every property, one element in every list, so each part of the type is serialized once.
    private static object? Populate(Type type, int depth, NullabilityInfo? info = null)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (underlying == typeof(string))
        {
            return "x";
        }

        if (underlying == typeof(DateOnly))
        {
            return new DateOnly(2027, 1, 2);
        }

        if (underlying == typeof(DateTime))
        {
            return new DateTime(2027, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        }

        if (underlying.IsEnum)
        {
            return Enum.GetValues(underlying).GetValue(0);
        }

        if (underlying.IsPrimitive || underlying == typeof(decimal))
        {
            return Convert.ChangeType(1, underlying);
        }

        if (underlying.IsArray)
        {
            var array = Array.CreateInstance(underlying.GetElementType()!, 1);
            array.SetValue(Populate(underlying.GetElementType()!, depth + 1), 0);
            return array;
        }

        if (underlying.IsGenericType)
        {
            var definition = underlying.GetGenericTypeDefinition();
            var arguments = underlying.GetGenericArguments();
            if (definition == typeof(Dictionary<,>) || definition == typeof(IReadOnlyDictionary<,>) || definition == typeof(IDictionary<,>))
            {
                var dictionary = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(arguments))!;
                dictionary.Add(Populate(arguments[0], depth + 1)!, Populate(arguments[1], depth + 1));
                if (arguments[1] == typeof(string) && info?.GenericTypeArguments is { Length: 2 } nullability && nullability[1].ReadState == NullabilityState.Nullable)
                {
                    dictionary.Add("masked", null);
                }

                if (arguments[1] == typeof(RatingResponse))
                {
                    // An attribute map: besides the exact value, a range and a masked (null) one, which the schema has to allow.
                    dictionary.Add("range", new RatingResponse { Min = 1, Max = 2 });
                    dictionary.Add("masked", null);
                }

                return dictionary;
            }

            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(arguments[0]))!;
            list.Add(Populate(arguments[0], depth + 1));
            return list;
        }

        var instance = Activator.CreateInstance(underlying)!;
        if (depth > 6)
        {
            return instance;
        }

        foreach (var property in underlying.GetProperties().Where(p => p is { CanWrite: true, SetMethod.IsPublic: true } && p.GetIndexParameters().Length == 0))
        {
            property.SetValue(instance, Populate(property.PropertyType, depth + 1, new NullabilityInfoContext().Create(property)));
        }

        return instance;
    }

    // The part of JSON Schema the exporter emits: type, properties, required, items, additionalProperties, enum, $ref, anyOf.
    private static void Validate(JsonNode? value, JsonNode schema, JsonNode root, string path, List<string> errors)
    {
        if (schema is JsonValue boolean)
        {
            if (!boolean.GetValue<bool>())
            {
                errors.Add($"{path}: not allowed");
            }

            return;
        }

        if (schema["$ref"]?.GetValue<string>() is { } reference)
        {
            var target = reference == "#" ? root : reference[2..].Split('/').Aggregate(root, (node, part) => node[part]!);
            Validate(value, target, root, path, errors);
            return;
        }

        if (schema["anyOf"] is JsonArray alternatives)
        {
            if (!alternatives.Any(a =>
                {
                    var inner = new List<string>();
                    Validate(value, a!, root, path, inner);
                    return inner.Count == 0;
                }))
            {
                errors.Add($"{path}: matches none of anyOf");
            }

            return;
        }

        if (schema["type"] is { } typeNode)
        {
            var types = typeNode is JsonArray array ? array.Select(t => t!.GetValue<string>()).ToArray() : [typeNode.GetValue<string>()];
            if (!types.Any(t => IsOfType(value, t)))
            {
                errors.Add($"{path}: {value?.ToJsonString() ?? "null"} is not {string.Join("|", types)}");
                return;
            }
        }

        if (schema["enum"] is JsonArray allowed && !allowed.Any(a => JsonNode.DeepEquals(a, value)))
        {
            errors.Add($"{path}: {value?.ToJsonString() ?? "null"} is not one of {allowed.ToJsonString()}");
        }

        switch (value)
        {
            case JsonObject obj:
                foreach (var name in (schema["required"] as JsonArray ?? []).Select(r => r!.GetValue<string>()).Where(r => !obj.ContainsKey(r)))
                {
                    errors.Add($"{path}: missing required '{name}'");
                }

                foreach (var (name, child) in obj)
                {
                    if (schema["properties"]?[name] is { } propertySchema)
                    {
                        Validate(child, propertySchema, root, $"{path}.{name}", errors);
                    }
                    else if (schema["additionalProperties"] is { } extra)
                    {
                        Validate(child, extra, root, $"{path}.{name}", errors);
                    }
                    else if (schema["properties"] is not null)
                    {
                        errors.Add($"{path}: '{name}' is not in the schema");
                    }
                }

                break;
            case JsonArray items when schema["items"] is { } itemSchema:
                for (var i = 0; i < items.Count; i++)
                {
                    Validate(items[i], itemSchema, root, $"{path}[{i}]", errors);
                }

                break;
        }
    }

    private static bool IsOfType(JsonNode? value, string type) => type switch
    {
        "null" => value is null,
        "object" => value is JsonObject,
        "array" => value is JsonArray,
        "string" => value is JsonValue v && v.GetValueKind() == JsonValueKind.String,
        "boolean" => value is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False,
        "integer" => value is JsonValue v && v.GetValueKind() == JsonValueKind.Number && decimal.Truncate(v.GetValue<decimal>()) == v.GetValue<decimal>(),
        "number" => value is JsonValue v && v.GetValueKind() == JsonValueKind.Number,
        _ => false,
    };

    private static string SourcePath([CallerFilePath] string path = "") => path;
}
