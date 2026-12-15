using FootballManager.Application.CareerNotes;

namespace FootballManager.Api.Extensions;

/// <summary>
/// Reads the career notes settings: the environment variables MCPFM_NOTES_PATH, MCPFM_NOTES_WRITE (default true),
/// MCPFM_NOTES_GIT and MCPFM_NOTES_GIT_PUSH, or the same in appsettings (CareerNotes:Path, :Write, :Git, :GitPush).
/// The environment variable wins.
/// </summary>
public static class CareerNotesConfiguration
{
    public static CareerNotesOptions Read(IConfiguration configuration)
    {
        return new CareerNotesOptions
        {
            Path = Text(configuration["MCPFM_NOTES_PATH"]) ?? Text(configuration["CareerNotes:Path"]),
            Write = Flag(configuration["MCPFM_NOTES_WRITE"] ?? configuration["CareerNotes:Write"], defaultValue: true),
            Git = Flag(configuration["MCPFM_NOTES_GIT"] ?? configuration["CareerNotes:Git"], defaultValue: false),
            GitPush = Flag(configuration["MCPFM_NOTES_GIT_PUSH"] ?? configuration["CareerNotes:GitPush"], defaultValue: false),
            SyncInterval = TimeSpan.FromSeconds(Seconds(configuration["MCPFM_NOTES_SYNC_INTERVAL_S"] ?? configuration["CareerNotes:SyncIntervalS"], 30)),
            GitSshCommand = Text(configuration["MCPFM_NOTES_GIT_SSH_COMMAND"] ?? configuration["CareerNotes:GitSshCommand"])
        };
    }

    private static double Seconds(string? value, double defaultValue) =>
        double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) && seconds >= 0 ? seconds : defaultValue;

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : Environment.ExpandEnvironmentVariables(value.Trim());

    internal static bool Flag(string? value, bool defaultValue)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            "true" or "1" or "yes" or "on" => true,
            "false" or "0" or "no" or "off" => false,
            _ => defaultValue
        };
    }
}
