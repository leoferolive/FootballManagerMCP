using FootballManager.Domain.Matches;
using FootballManager.Domain.Messages;
using FootballManager.Domain.Writes;

namespace FootballManager.Domain.Flow;

/// <summary>What continue_game planned (a dry run) or did (an apply): the game before and after, and why it stopped.</summary>
public class ContinueRun
{
    /// <summary>False for a dry run, which presses nothing.</summary>
    public bool Applied { get; set; }

    public ContinueUntil Until { get; set; }
    public DateOnly? TargetDate { get; set; }
    public int MaxPresses { get; set; }

    public FlowSnapshot Before { get; set; } = new();

    /// <summary>The game after the last click settled; the same as <see cref="Before"/> for a dry run.</summary>
    public FlowSnapshot After { get; set; } = new();

    /// <summary>Clicks sent (each one waited for to settle before the next).</summary>
    public int Presses { get; set; }

    /// <summary>Clicks that showed an effect and settled.</summary>
    public int Settled { get; set; }

    /// <summary>Clicks the game or plugin refused.</summary>
    public int Refused { get; set; }

    /// <summary>Clicks sent whose effect wasn't seen to settle (no effect shown, or still processing at the deadline).</summary>
    public int NotConfirmed { get; set; }

    /// <summary>A navigation click (Fixtures/Results) showed no change and no later click settled the run: whether it opened the screen is unknown.</summary>
    public bool NavigationUnconfirmed { get; set; }

    /// <summary>Why it stopped, or for a dry run that would press: None.</summary>
    public ContinueStop StoppedBecause { get; set; }

    public string? StopDetail { get; set; }

    /// <summary>Messages that arrived during the run (ids above the newest before it).</summary>
    public List<InboxMessage> NewMessages { get; set; } = [];

    /// <summary>The newest message id before the run (null when it couldn't be read).</summary>
    public int? NewestMessageBefore { get; set; }

    /// <summary>The user's matches played during the run (a click never plays one, so this is normally empty).</summary>
    public List<MatchSummary> Results { get; set; } = [];

    /// <summary>What a plan token binds to: the state the dry run saw and the request.</summary>
    public string StepKey { get; set; } = string.Empty;

    public List<string> Notes { get; set; } = [];

    /// <summary>Things the user should act on, e.g. the next match has no starting eleven selected.</summary>
    public List<string> Warnings { get; set; } = [];

    /// <summary>The dry run's one step "advance", or the clicks: planned, done, refused or not confirmed.</summary>
    public StepCounts Counts => new()
    {
        Planned = !Applied && StoppedBecause == ContinueStop.None ? 1 : 0,
        Done = Settled,
        Failed = Refused,
        Unknown = NotConfirmed
    };

    public string Summary => Counts.Describe();
}
