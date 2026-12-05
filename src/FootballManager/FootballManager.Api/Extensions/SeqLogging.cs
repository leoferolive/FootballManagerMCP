using Serilog;

namespace FootballManager.Api.Extensions;

/// <summary>
/// Sends logs to Seq only when a Seq server is configured. Seq is optional (docker-compose.yml starts it on
/// request), and a sink pointed at a server that isn't there keeps retrying in the background and reports failures
/// on every batch, which is noise for everyone running the API without it.
/// </summary>
public static class SeqLogging
{
    /// <summary>The configuration key (Seq__ServerUrl as an environment variable) holding the Seq server's address.</summary>
    public const string ServerUrlKey = "Seq:ServerUrl";

    /// <summary>The Seq address, or null when none is configured (missing or blank).</summary>
    public static string? GetServerUrl(IConfiguration configuration)
    {
        var url = configuration[ServerUrlKey];

        return string.IsNullOrWhiteSpace(url) ? null : url.Trim();
    }

    /// <summary>Adds the Seq sink when <see cref="ServerUrlKey"/> is configured; otherwise leaves the logger as it is.</summary>
    public static LoggerConfiguration WriteToSeqIfConfigured(this LoggerConfiguration loggerConfig, IConfiguration configuration)
    {
        var url = GetServerUrl(configuration);

        return url is null ? loggerConfig : loggerConfig.WriteTo.Seq(url);
    }
}
