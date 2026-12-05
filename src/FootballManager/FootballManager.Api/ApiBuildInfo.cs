using System.Reflection;

namespace FootballManager.Api;

/// <summary>The API's version, the one string behind api.version in the game status and the X-MCPFM-Version header.</summary>
public static class ApiBuildInfo
{
    /// <summary>The informational version without a +commit suffix, e.g. 0.13.1-br.1.</summary>
    public static string Version { get; } =
        (typeof(ApiBuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
         ?? typeof(ApiBuildInfo).Assembly.GetName().Version?.ToString() ?? "unknown").Split('+')[0];
}
