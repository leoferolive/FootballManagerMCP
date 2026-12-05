namespace McpServer.Autostart;

/// <summary>Says when the running API isn't the version this MCP server was built with (an old API left running after an update).</summary>
public static class ApiVersionCheck
{
    /// <summary>The warning, or null when the versions agree (or the API isn't answering).</summary>
    public static string? Warning(ApiHealth health, string mcpVersion)
    {
        if (!health.Healthy)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(health.Version))
        {
            return $"MCPFM: the running API doesn't report a version, so it is older than this MCP server ({mcpVersion}). " +
                   "Stop it and start the new one (with MCPFM_API_AUTOSTART=true it starts by itself on the next call).";
        }

        return string.Equals(health.Version, mcpVersion, StringComparison.Ordinal)
            ? null
            : $"MCPFM: the running API is version {health.Version} but this MCP server is {mcpVersion}. " +
              "Stop the API and start the one that came with this MCP server, or tools may not match.";
    }

    /// <summary>One probe at start-up; never throws, never blocks the server.</summary>
    public static async Task CheckAsync(IApiHealthProbe probe, string mcpVersion, Action<string> log)
    {
        try
        {
            var warning = Warning(await probe.CheckAsync(CancellationToken.None), mcpVersion);
            if (warning is not null)
            {
                log(warning);
            }
        }
        catch (Exception)
        {
            // Best effort.
        }
    }
}
