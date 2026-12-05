using FootballManager.Domain.Status;

namespace FootballManager.Infrastructure.Clients;

// The plugin's /status answers in text, one "key: value" line each:
//   bridge: MCPFM Bridge 0.13.1
//   product: Football Manager 27 27.1.1.2511875
//   unity: 6000.3.18f1-custom
//   focused: True, runInBackground: True
// A name and its version share a line, the version being the last word.
internal static class StatusText
{
    public static (PluginStatus Plugin, GameInfo Game) Parse(string text)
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
