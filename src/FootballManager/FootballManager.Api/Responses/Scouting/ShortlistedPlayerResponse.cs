namespace FootballManager.Api.Responses.Scouting;

public class ShortlistedPlayerResponse
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }

    /// <summary>As the game reads back after he was added; for a dry run, as it is now.</summary>
    public bool? IsShortlisted { get; set; }

    /// <summary>Only when it differs from the first player's.</summary>
    public string? Choice { get; set; }

    /// <summary>Only when it says something other than the first player's.</summary>
    public string? Confirmation { get; set; }

    /// <summary>Only sent when true: he was sent, but the game stopped answering or didn't show him on the shortlist afterwards, so whether it took isn't known.</summary>
    public bool? Unconfirmed { get; set; }
}
