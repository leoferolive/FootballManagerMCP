namespace FootballManager.Api.PlanTokens;

/// <summary>Configuration section "PlanTokens" of appsettings.json.</summary>
public class PlanTokenOptions
{
    public const string SectionName = "PlanTokens";

    /// <summary>
    /// True (the default): applying a write needs the planToken its dry run returned. False: a write without a token is
    /// accepted as before (with the tools' own checks, e.g. expectedPlayers); a token that is sent is still checked.
    /// </summary>
    public bool Required { get; set; } = true;

    /// <summary>How long a dry run's token can be applied, in minutes.</summary>
    public int TtlMinutes { get; set; } = 10;
}
