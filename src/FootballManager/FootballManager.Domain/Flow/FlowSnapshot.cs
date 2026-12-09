namespace FootballManager.Domain.Flow;

/// <summary>
/// Where the game's flow stands at one moment. Anything the game didn't answer is null, and the rules read a null as
/// "not sure" (fails closed), never as "nothing there".
/// </summary>
public class FlowSnapshot
{
    public bool SaveLoaded { get; set; } = true;

    public DateOnly? Date { get; set; }

    /// <summary>The date as the plugin wrote it (its /write-check), sent back as expectDate with a click so the plugin refuses it if the date moved.</summary>
    public string? RawDate { get; set; }

    /// <summary>The Continue button's State in the game's own words ("CanContinue", "Processing"...).</summary>
    public string? State { get; set; }

    /// <summary>The game's GameProcessing flag.</summary>
    public bool? Processing { get; set; }

    /// <summary>NumberUnreadMessages.</summary>
    public int? Unread { get; set; }

    /// <summary>ManagerResponseRequiredCount: messages waiting for an answer.</summary>
    public int? MustRespond { get; set; }

    /// <summary>The date of the user's next fixture; null when there is none or it couldn't be read (see <see cref="NoFixture"/>).</summary>
    public DateOnly? NextMatchDate { get; set; }

    /// <summary>The game said the user's team has no next fixture (its answer as empty), as opposed to not answering.</summary>
    public bool NoFixture { get; set; }

    /// <summary>A match of the user's team is being played now (the plugin's combined signal); null when unsure.</summary>
    public bool? LiveMatch { get; set; }

    /// <summary>Everything the rules need was answered.</summary>
    public bool IsComplete =>
        Date is not null && State is not null && Processing is not null && Unread is not null && MustRespond is not null
        && LiveMatch is not null && (NextMatchDate is not null || NoFixture);
}
