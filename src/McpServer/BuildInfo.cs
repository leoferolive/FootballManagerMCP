using System.Reflection;

namespace McpServer;

public static class BuildInfo
{
    // The informational version without a +commit suffix, so what clients see is the release version (0.13.1-br.1).
    public static string Version { get; } = Clean(
        typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(BuildInfo).Assembly.GetName().Version?.ToString());

    public static string Clean(string? version) =>
        string.IsNullOrWhiteSpace(version) ? "unknown" : version.Split('+')[0];
}
