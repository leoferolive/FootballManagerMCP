using System.Text.Json;
using FootballManager.Domain.Status;

namespace FootballManager.Infrastructure.Clients;

// The plugin's /status?format=json answers in JSON:
//   {"bridge":{"name":"MCPFM Bridge","version":"0.14.0"},"product":{"name":"Football Manager 27","version":"27.1.1.2511875"},
//    "unity":"6000.3.18f1-custom","focused":true,"runInBackground":true,...}
// A plugin that predates the parameter ignores it and answers in text, one "key: value" line each:
//   bridge: MCPFM Bridge 0.13.1
//   product: Football Manager 27 27.1.1.2511875
//   unity: 6000.3.18f1-custom
//   focused: True, runInBackground: True
// A name and its version share a line, the version being the last word.
internal static class StatusText
{
    public const string Query = "?format=json";

    // Takes either answer: the JSON when the body is an object that reads, the text otherwise.
    public static (PluginStatus Plugin, GameInfo Game) Parse(string body)
    {
        // A body that starts with a byte order mark would not look like JSON; drop it first.
        body = body.TrimStart('﻿');
        return body.TrimStart().StartsWith('{') && TryParseJson(body) is { } parsed ? parsed : ParseText(body);
    }

    private static (PluginStatus Plugin, GameInfo Game)? TryParseJson(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var bridge = root.TryGetProperty("bridge", out var b) ? b : default;
            var product = root.TryGetProperty("product", out var p) ? p : default;

            var plugin = new PluginStatus { Reachable = true, Name = Str(bridge, "name"), Version = Str(bridge, "version") };
            var game = new GameInfo
            {
                Product = Str(product, "name"),
                Version = Str(product, "version"),
                Unity = Str(root, "unity"),
                Focused = root.TryGetProperty("focused", out var focused) && focused.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? focused.GetBoolean()
                    : null
            };

            return (plugin, game);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Str(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
               && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : null;
    }

    private static (PluginStatus Plugin, GameInfo Game) ParseText(string text)
    {
        var lines = text
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(':', 2, StringSplitOptions.TrimEntries))
            .Where(parts => parts.Length == 2)
            .GroupBy(parts => parts[0])
            .ToDictionary(group => group.Key, group => group.First()[1]);

        var (bridgeName, bridgeVersion) = NameAndVersion(Line(lines, "bridge"));
        var (product, gameVersion) = NameAndVersion(Line(lines, "product"));

        var plugin = new PluginStatus { Reachable = true, Name = bridgeName, Version = bridgeVersion };
        var game = new GameInfo { Product = product, Version = gameVersion, Unity = Line(lines, "unity"), Focused = Focused(Line(lines, "focused")) };

        return (plugin, game);
    }

    private static string? Line(Dictionary<string, string> lines, string key)
    {
        return lines.TryGetValue(key, out var value) && value.Length > 0 ? value : null;
    }

    private static (string? Name, string? Version) NameAndVersion(string? text)
    {
        if (text is null)
        {
            return (null, null);
        }

        var space = text.LastIndexOf(' ');
        return space < 0 ? (text, null) : (text[..space], text[(space + 1)..]);
    }

    // "True, runInBackground: True": the first value is the window's focus.
    private static bool? Focused(string? text)
    {
        var first = text?.Split(',')[0].Trim();
        return bool.TryParse(first, out var focused) ? focused : null;
    }
}
