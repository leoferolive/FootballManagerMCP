using FootballManager.Domain.Flow;

namespace FootballManager.Application.Services;

/// <summary>What continue_game does next, from what it reads: press, wait, or stop (and why).</summary>
public readonly record struct ContinueVerdict(ContinueAction Action, ContinueStop Reason, string? Detail)
{
    public static ContinueVerdict Press() => new(ContinueAction.Press, ContinueStop.None, null);

    public static ContinueVerdict Wait(string detail) => new(ContinueAction.Wait, ContinueStop.Busy, detail);

    public static ContinueVerdict Stop(ContinueStop reason, string detail) => new(ContinueAction.Stop, reason, detail);
}

public enum ContinueAction
{
    Press,
    Wait,
    Stop
}

/// <summary>
/// The one place that says whether continue_game may press Continue in a state, with nothing of the game in it.
///
/// ASSUMED (from the Continue states seen live in the 2026-12-07 captures, to be confirmed with a click): a click in
/// <see cref="PressStates"/> moves the game's flow on (the next message, the next screen of the continue flow, or the
/// next days) and never enters a match by itself; a match is entered only from the pre-match screens
/// (<see cref="PreMatchStates"/>), which this tool never presses in, and the tool stops on match day (the date of the
/// next fixture) without pressing. Anything not named here is not pressed in.
/// </summary>
public static class ContinueRules
{
    /// <summary>States where the game is idle and a click moves the flow on: the only ones the tool presses in.</summary>
    public static readonly IReadOnlySet<string> PressStates = new HashSet<string>(StringComparer.Ordinal)
    {
        "CanContinue", "Messages", "NextUnreadMessage", "Fixtures", "Results"
    };

    /// <summary>
    /// Press states whose button label opens a screen first (seen live in Fixtures: "Jogos de Hoje"): the first click only
    /// navigates, with no change in state, date or messages, and the next one processes. One click without a visible effect
    /// there counts as "screen opened", once in a row.
    /// </summary>
    public static readonly IReadOnlySet<string> NavigationStates = new HashSet<string>(StringComparer.Ordinal)
    {
        "Fixtures", "Results"
    };

    /// <summary>A click without a visible effect in this state may have opened a screen, if the one before it didn't.</summary>
    public static bool MayOpenScreen(string? state, bool openedScreenJustBefore)
    {
        return !openedScreenJustBefore && state is not null && NavigationStates.Contains(state);
    }

    /// <summary>The game works or saves: the tool waits for them to end and never presses in them.</summary>
    public static readonly IReadOnlySet<string> BusyStates = new HashSet<string>(StringComparer.Ordinal)
    {
        "Processing", "Saving", "NeedHumanManagerAndSaving", "Waiting"
    };

    /// <summary>The screens before the whistle: the next click enters the match. Never pressed in.</summary>
    public static readonly IReadOnlySet<string> PreMatchStates = new HashSet<string>(StringComparer.Ordinal)
    {
        "Tactics", "TeamNews", "SubmitTeam", "SquadNumbers", "PenaltyTakers"
    };

    /// <summary>The match flow's states, as seen live and listed by the plugin's write rules.</summary>
    public static readonly IReadOnlySet<string> MatchFlowStates = new HashSet<string>(StringComparer.Ordinal)
    {
        "MatchLoading", "StepOntoThePitch", "WarmUp", "TeamTalk", "Match", "AttendMatch", "SecondHalf", "ExtraTime", "Penalties",
        "FullTimeTeamTalk", "PostMatchReaction", "TunnelInterview", "PressConference", "LeaveMatch", "LatestScores", "FullTimeMatchReport"
    };

    /// <summary>The game is working or can't be read as idle: a click now would be a click on a game that isn't ready.</summary>
    public static bool IsBusy(FlowSnapshot snapshot)
    {
        return snapshot.Processing is true || snapshot.State is not null && BusyStates.Contains(snapshot.State);
    }

    /// <param name="snapshot">The game now.</param>
    /// <param name="until">How far the run goes.</param>
    /// <param name="target">The date for <see cref="ContinueUntil.Date"/>.</param>
    /// <param name="maxPresses">The cap on clicks.</param>
    /// <param name="presses">Clicks already made in this run.</param>
    /// <param name="baselineUnread">The lowest unread count seen since the run began: only more than that is a new message.</param>
    /// <param name="newMessageSeen">The inbox's newest message id is above the newest one when the run began.</param>
    public static ContinueVerdict Decide(
        FlowSnapshot snapshot, ContinueUntil until, DateOnly? target, int maxPresses, int presses, int baselineUnread, bool newMessageSeen = false)
    {
        if (!snapshot.SaveLoaded)
        {
            return ContinueVerdict.Stop(ContinueStop.NoSave, "No save is loaded: open a career save first.");
        }

        // A match is the first thing: whatever else the game says, never click while one is on.
        if (snapshot.LiveMatch is true || snapshot.State is { } flow && MatchFlowStates.Contains(flow))
        {
            return ContinueVerdict.Stop(ContinueStop.MatchFlow,
                $"A match is being played or its flow is on screen (state {snapshot.State ?? "unknown"}): continue_game never enters a match.");
        }

        if (snapshot.State is null)
        {
            return ContinueVerdict.Stop(ContinueStop.Unreadable, "The game didn't say its Continue state, so nothing is pressed.");
        }

        if (IsBusy(snapshot))
        {
            return ContinueVerdict.Wait($"The game is working (state {snapshot.State}, processing {snapshot.Processing?.ToString() ?? "unknown"}).");
        }

        if (snapshot.LiveMatch is null || snapshot.Processing is null || snapshot.Date is null || snapshot.Unread is null || snapshot.MustRespond is null
            || snapshot.NextMatchDate is null && !snapshot.NoFixture)
        {
            return ContinueVerdict.Stop(ContinueStop.Unreadable,
                "The game didn't answer something needed to be sure it is safe (" + Missing(snapshot) + "), so nothing is pressed.");
        }

        if (snapshot.State == "Disabled")
        {
            return ContinueVerdict.Stop(ContinueStop.Blocked, "The Continue button is disabled: the game blocks it.");
        }

        if (snapshot.State == "NeedAction")
        {
            return ContinueVerdict.Stop(ContinueStop.NeedAction, "A decision is pending in the game (state NeedAction): the user must act on it.");
        }

        if (PreMatchStates.Contains(snapshot.State))
        {
            return ContinueVerdict.Stop(ContinueStop.MatchDay,
                $"The pre-match screens are open (state {snapshot.State}): the next click would enter the match.");
        }

        if (!PressStates.Contains(snapshot.State))
        {
            return ContinueVerdict.Stop(ContinueStop.UnknownState,
                $"The Continue state '{snapshot.State}' isn't one continue_game knows to be safe to press in.");
        }

        if (snapshot.MustRespond > 0)
        {
            return ContinueVerdict.Stop(ContinueStop.MustRespond,
                $"{snapshot.MustRespond} message(s) need an answer (ManagerResponseRequiredCount): the game blocks Continue on them. Answer them in the game or with reply_to_message.");
        }

        // until=next_match only stops for what blocks the way (an answer needed, a match, an unknown state), not for news.
        if (until != ContinueUntil.NextMatch && (snapshot.Unread > baselineUnread || newMessageSeen))
        {
            return ContinueVerdict.Stop(ContinueStop.NewMessage,
                snapshot.Unread > baselineUnread
                    ? $"{snapshot.Unread - baselineUnread} new unread message(s) arrived (unread {snapshot.Unread}, lowest seen {baselineUnread})."
                    : "A message newer than the newest one when the run began arrived.");
        }

        if (!snapshot.NoFixture)
        {
            var days = snapshot.NextMatchDate!.Value.DayNumber - snapshot.Date.Value.DayNumber;

            if (days <= 0)
            {
                return ContinueVerdict.Stop(ContinueStop.MatchDay,
                    $"It is match day (the next fixture is {snapshot.NextMatchDate:yyyy-MM-dd}): continue_game never enters a match.");
            }
        }

        if (until == ContinueUntil.Date && target is { } day && snapshot.Date >= day)
        {
            return ContinueVerdict.Stop(ContinueStop.TargetDate, $"The game is at {snapshot.Date:yyyy-MM-dd}, the target date {day:yyyy-MM-dd} or later.");
        }

        if (until == ContinueUntil.NextStep && presses >= 1)
        {
            return ContinueVerdict.Stop(ContinueStop.NextStep, "The one click of until=next_step was made.");
        }

        if (presses >= maxPresses)
        {
            return ContinueVerdict.Stop(ContinueStop.MaxPresses, $"The cap of {maxPresses} click(s) (maxPresses) was reached.");
        }

        return ContinueVerdict.Press();
    }

    /// <summary>A match is on or the state is a match one: the rules stop on it whatever else the game left unanswered.</summary>
    public static bool StopsWithoutDetail(FlowSnapshot snapshot)
    {
        return snapshot.LiveMatch is true || snapshot.State is { } state && (MatchFlowStates.Contains(state) || PreMatchStates.Contains(state));
    }

    /// <summary>
    /// Whether the click changed what the tool can see of the game: a busy read, or a difference between two values the game
    /// answered (a value it didn't answer is not a change: a stuck or silent game must not pass for a click that worked).
    /// </summary>
    public static bool Changed(FlowSnapshot before, FlowSnapshot now)
    {
        return IsBusy(now)
               || now.State is not null && before.State is not null && now.State != before.State
               || now.Date is not null && before.Date is not null && now.Date != before.Date
               || now.Unread is not null && before.Unread is not null && now.Unread != before.Unread
               || now.MustRespond is not null && before.MustRespond is not null && now.MustRespond != before.MustRespond;
    }

    /// <summary>Two reads that say the same of everything the rules look at.</summary>
    public static bool Same(FlowSnapshot a, FlowSnapshot b)
    {
        return a.State == b.State && a.Date == b.Date && a.Unread == b.Unread && a.MustRespond == b.MustRespond
               && a.NextMatchDate == b.NextMatchDate && a.NoFixture == b.NoFixture && a.LiveMatch == b.LiveMatch && a.Processing == b.Processing;
    }

    /// <summary>The key a plan token binds to: the request and what the dry run saw of the game.</summary>
    public static string KeyOf(FlowSnapshot snapshot, ContinueUntil until, DateOnly? target, int maxPresses)
    {
        return $"{until}|{target:yyyy-MM-dd}|{maxPresses}|{snapshot.Date:yyyy-MM-dd}|{snapshot.State}|{snapshot.NextMatchDate:yyyy-MM-dd}|{snapshot.NoFixture}|{snapshot.Unread}|{snapshot.MustRespond}";
    }

    private static string Missing(FlowSnapshot snapshot)
    {
        var missing = new List<string>();

        if (snapshot.LiveMatch is null)
        {
            missing.Add("whether a match is live");
        }

        if (snapshot.Processing is null)
        {
            missing.Add("whether the game is processing");
        }

        if (snapshot.Date is null)
        {
            missing.Add("the date");
        }

        if (snapshot.Unread is null)
        {
            missing.Add("the unread messages");
        }

        if (snapshot.MustRespond is null)
        {
            missing.Add("the messages needing an answer");
        }

        if (snapshot.NextMatchDate is null && !snapshot.NoFixture)
        {
            missing.Add("the next fixture");
        }

        return string.Join(", ", missing);
    }
}
