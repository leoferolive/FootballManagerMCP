namespace FootballManager.Plugin.Writes;

// What the WriteGuard decides from what it read, with nothing of the game in it: the one place that says when a change
// is let through. The plugin's /write-check answers with this verdict, and the API's status reports that answer
// instead of keeping a rule of its own. This file is also compiled into the test project (it has no game references).
//
// The Continue button's state (ContinueFlowState, FM.UI.dll, FM 27.1.1) says where the game is in its flow. Only the
// states listed here let a change through, so a state a game patch adds is refused until someone vets it here.
internal static class WriteRules
{
    // The State is the Continue flow's step, not the screen on show: live, it read "Fixtures" while the button said
    // "Resposta necessária" (a response needed). So these say what the flow is doing, not what the user sees. The
    // game is idle in each of them: nothing runs in the background that a change could
    // collide with. The ones near a match stay open on purpose: before the whistle is when the user wants to change the
    // tactic (Tactics, SubmitTeam, SquadNumbers, PenaltyTakers); the match itself is still caught by IsDuringMatch or the next fixture's flag.
    // Allowed:
    //   CanContinue          idle, nothing pending (seen live).
    //   NeedAction           a decision is pending; the game is idle (to be confirmed in game).
    //   NextUnreadMessage    idle, a message waits.
    //   Messages             the inbox (seen live).
    //   Tactics              the tactics screen before a match: the editing the tool exists for.
    //   TeamNews             the team news screen before a match.
    //   SubmitTeam           the lineup is still open, not yet submitted.
    //   SquadNumbers, PenaltyTakers, Training, Fixtures, Results, CompetitionHub, CompetitionOverview, TransferHub,
    //   DataHub, NewsForYou, NewsAggregator, AroundTheWorld, ManagerVacancies, YouthSetup
    //                        steps of the continue flow or hubs (Fixtures seen live).
    // Portal is left out until seen in game: its meaning is unknown.
    // Everything else is refused, notably: Processing, Saving, NeedHumanManagerAndSaving, Waiting, Disabled (the game
    // works or is blocked), MatchLoading, StepOntoThePitch, WarmUp, TeamTalk (the tactic is being frozen for the
    // match, possibly before IsLiveMatch is true), Match, AttendMatch, SecondHalf, ExtraTime, Penalties,
    // FullTimeTeamTalk, PostMatchReaction, TunnelInterview, PressConference, LeaveMatch, LatestScores,
    // FullTimeMatchReport (match flow), OnHoliday, AddingHumanManager, NeedHumanManager (no manager acting), Portal (not
    // seen in game yet), and any state not named above.
    public static readonly IReadOnlySet<string> AllowedStates = new HashSet<string>(StringComparer.Ordinal)
    {
        "CanContinue", "NeedAction", "NextUnreadMessage", "Messages", "Tactics", "TeamNews", "SubmitTeam", "SquadNumbers",
        "PenaltyTakers", "Training", "Fixtures", "Results", "CompetitionHub", "CompetitionOverview", "TransferHub", "DataHub",
        "NewsForYou", "NewsAggregator", "AroundTheWorld", "ManagerVacancies", "YouthSetup"
    };

    /// <param name="saveLoaded">False when the user's manager is a null reference: no career open.</param>
    /// <param name="continueState">The Continue button's State; null when the game didn't answer.</param>
    /// <param name="duringUnanswered">The game never answered IsDuringMatch (liveMatch then rests on the fixture flag alone).</param>
    /// <param name="liveMatch">True during the user's match, false when none, null when the game didn't say.</param>
    /// <param name="noFixture">The game said there is no next fixture at all (nothing to play, so no match day).</param>
    public static WriteVerdict Evaluate(bool saveLoaded, string? continueState, bool? liveMatch, bool duringUnanswered, bool noFixture = false)
    {
        if (!saveLoaded)
        {
            return WriteVerdict.Refuse("No save is loaded: open a career save first.");
        }

        if (string.IsNullOrEmpty(continueState))
        {
            return WriteVerdict.Refuse("The game didn't say what it is doing (the Continue button's state), so nothing was written. Try again.");
        }

        if (!AllowedStates.Contains(continueState))
        {
            return WriteVerdict.Refuse(
                $"The game is in the state '{continueState}' (processing, saving or in the match flow, or a state not known to be safe); "
                + "writes are refused. Wait for it to return to CanContinue.");
        }

        // Live, IsDuringMatch was true in CanContinue at the opening whistle (and its read peaked at 978 ms there), so with no
        // IsDuringMatch answer CanContinue can't be called idle while a fixture is pending: it may be match day.
        if (duringUnanswered && liveMatch is false && continueState == "CanContinue" && !noFixture)
        {
            return WriteVerdict.Refuse(
                "The game didn't say in time whether a match is starting; with a fixture ahead that can't be ruled out in 'CanContinue'. "
                + "Wait a moment and try again.");
        }

        if (duringUnanswered && liveMatch is false && !DegradedIdleStates.Contains(continueState))
        {
            return WriteVerdict.Refuse(
                $"The game didn't say whether a match is being played (IsDuringMatch), and in the state '{continueState}' that can't be ruled out "
                + $"(only {string.Join(", ", System.Linq.Enumerable.OrderBy(DegradedIdleStates, state => state, StringComparer.Ordinal))} are trusted idle then), so nothing was written. Try again.");
        }

        return liveMatch switch
        {
            true => WriteVerdict.Refuse("A match is being played; writes are refused until it's over."),
            null => WriteVerdict.Refuse("The game didn't say whether a match is being played, so nothing was written. Try again."),
            false => WriteVerdict.Allow()
        };
    }

    // Whether the live-match reads can stop being waited for (#17). A state off the allow-list refuses the write whatever the
    // match says, so there the next fixture's flag is not waited for: the game never answers it while it is processing
    // (seen live: the whole timeout, about 3.2 s, went on it, ending in liveMatch null). IsDuringMatch is still waited for
    // up to the deadline, since it is what tells a match from a busy game. In an allowed state both are waited for.
    public static bool LiveReadsDone(string? continueState, bool duringReceived, bool fixtureReceivedOrNone, long elapsedMs, int duringDeadlineMs)
    {
        var duringDone = duringReceived || elapsedMs >= duringDeadlineMs;
        var fixtureDone = fixtureReceivedOrNone || !string.IsNullOrEmpty(continueState) && !AllowedStates.Contains(continueState);

        return duringDone && fixtureDone;
    }

    // IsDuringMatch counts as answered only when the live signal came out of it: with the game not saying (the flag unanswered,
    // or the match still unknown because the reads didn't finish) the answer is not "answered, live null" but unanswered.
    public static bool DuringAnswered(LiveSignal live) => !live.DuringUnanswered && live.Live is not null;

    // A match is live when either signal says so: the next fixture's IsLiveMatch or the game's IsDuringMatch. The first
    // can stay false for a user's match that is already loading or rolling (seen live), so a true on either wins; with
    // no true, both must say false, and one that didn't answer leaves it unknown (fails closed).
    // IsDuringMatch answers false while idle (captured live, if slowly: peaks of 978 ms), but a missing answer is still
    // treated apart from a missing fixture flag: with the fixture flag false and no IsDuringMatch answer the match is read as none (Live false) but
    // DuringUnanswered is set, and Evaluate then lets through only DegradedIdleStates.
    public readonly record struct LiveSignal(bool? Live, bool DuringUnanswered, bool NoFixture = false);

    public static LiveSignal Resolve(bool? fixtureLive, bool? duringMatch, bool noFixture = false)
    {
        return fixtureLive is false && duringMatch is null
            ? new LiveSignal(false, true, noFixture)
            : new LiveSignal(CombineLive(fixtureLive, duringMatch), false, noFixture);
    }

    // Without a trustworthy live signal (IsDuringMatch unanswered) only these states let a change through: the ones seen
    // idle in the match-day /write-check logs (CanContinue only with no fixture ahead, see Evaluate). Everything else on the allow-list, and anything unknown, is refused, the
    // states next to a match above all (Tactics, SubmitTeam...), where a match may be starting.
    public static readonly IReadOnlySet<string> DegradedIdleStates = new HashSet<string>(StringComparer.Ordinal)
    {
        "CanContinue", "Messages", "Fixtures", "Results"
    };

    public static bool? CombineLive(bool? fixtureLive, bool? duringMatch)
    {
        if (fixtureLive is true || duringMatch is true)
        {
            return true;
        }

        return fixtureLive is false && duringMatch is false ? false : null;
    }

    // The check repeated just before the write, from the last values the guard's bindings received. The game updates
    // them a few frames after a change, so this narrows the window rather than closing it. A save is loaded: the
    // write got this far. Returns why the write must stop, or null to go ahead. A Continue clicked between the guard
    // and the write shows as a state off the allow-list, a live match or a date other than the one the write began
    // on; a binding with no answer fails closed like everywhere else.
    public static string? Revalidate(string? continueState, bool? liveMatch, string? expectedDate, string? currentDate, bool duringUnanswered, bool noFixture = false)
    {
        var verdict = Evaluate(true, continueState, liveMatch, duringUnanswered, noFixture);

        if (!verdict.Allowed)
        {
            return "The game changed while this write was being prepared; nothing was written. " + verdict.Reason;
        }

        // Without an expected date there's nothing to compare the current one with, and the guard always supplies one.
        return DateChange(expectedDate, currentDate);
    }

    // What WriteLatch.Verify decides from the values it read: Revalidate, then, for /continue (continueCheck given),
    // ContinueRefusal. Pure, so the last-moment check is testable without the game. Returns why the write must stop, or null.
    public static string? LatchRefusal(
        string? continueState, bool? liveMatch, string? expectedDate, string? currentDate, bool duringUnanswered, bool noFixture,
        (string? ExpectState, FixtureDay Context, FixtureDay Own)? continueCheck)
    {
        var reason = Revalidate(continueState, liveMatch, expectedDate, currentDate, duringUnanswered, noFixture);

        if (reason is null && continueCheck is { } check)
        {
            reason = ContinueRefusal(continueState, liveMatch, currentDate, check.Context, check.Own, check.ExpectState);
        }

        return reason;
    }

    // /continue has a rule of its own on top of Evaluate: the allow-list lets the pre-match steps through for edits, but
    // a Continue from them enters the match (seen live: from SubmitTeam the next click already starts it, and at the
    // opening whistle the state is CanContinue with IsDuringMatch true). Pressing it must never start the user's match.
    public static readonly IReadOnlySet<string> PreMatchStates = new HashSet<string>(StringComparer.Ordinal)
    {
        "Tactics", "TeamNews", "SubmitTeam", "SquadNumbers", "PenaltyTakers"
    };

    /// <summary>
    /// Whether /continue still needs the fixtures' dates to decide: false when the state alone already refuses it
    /// (pre-match, off the allow-list, not the expected one), so nothing is waited for.
    /// </summary>
    public static bool FixtureDatesMatter(string? continueState, string? expectState = null)
    {
        return !string.IsNullOrEmpty(continueState)
               && (string.IsNullOrEmpty(expectState) || string.Equals(expectState, continueState, StringComparison.Ordinal))
               && !PreMatchStates.Contains(continueState)
               && AllowedStates.Contains(continueState);
    }

    /// <summary>
    /// Whether /continue's reads can stop waiting for the fixtures' dates: not needed, or not mattering in this state, or
    /// both teams answered (a date or "no fixture"), or the deadline passed (the missing date then refuses in ContinueRefusal).
    /// </summary>
    public static bool FixtureDatesDone(
        bool needed, string? continueState, string? expectState, bool contextAnswered, bool contextNone, bool ownAnswered, bool ownNone,
        long elapsedMs, int deadlineMs)
    {
        return !needed || !FixtureDatesMatter(continueState, expectState)
               || (contextAnswered || contextNone) && (ownAnswered || ownNone)
               || elapsedMs >= deadlineMs;
    }

    /// <summary>A next fixture as read: its date (null when unanswered) and whether the game said there is none.</summary>
    public readonly record struct FixtureDay(string? Date, bool None);

    /// <summary>Why /continue must not be pressed now, or null to go ahead (fails closed on anything unanswered).</summary>
    /// <param name="continueState">The Continue button's State; null when the game didn't answer.</param>
    /// <param name="liveMatch">True during the user's match, false when none, null when unknown.</param>
    /// <param name="currentDate">The game's current date (yyyy-MM-dd); null when it didn't answer.</param>
    /// <param name="contextFixture">The next fixture of Human.Team, which another tool may have switched to another team.</param>
    /// <param name="ownFixture">The next fixture of Club.MainTeam, the user's own team, which doesn't depend on the context.</param>
    /// <param name="expectState">When given, the state the caller saw; any other state refuses.</param>
    public static string? ContinueRefusal(string? continueState, bool? liveMatch, string? currentDate, FixtureDay contextFixture, FixtureDay ownFixture, string? expectState = null)
    {
        if (string.IsNullOrEmpty(continueState))
        {
            return "Continue refused: the game didn't say what the Continue button is doing, so it was not pressed. Try again.";
        }

        if (!string.IsNullOrEmpty(expectState) && !string.Equals(expectState, continueState, StringComparison.Ordinal))
        {
            return $"Continue refused: expected the state '{expectState}' but the game is in '{continueState}' (it moved on); nothing was pressed.";
        }

        if (PreMatchStates.Contains(continueState))
        {
            return $"Continue refused: the state '{continueState}' is a step before the match, and Continue from it would enter the match. "
                   + "Press Continue in the game yourself to play it.";
        }

        if (liveMatch is not false || !AllowedStates.Contains(continueState))
        {
            return $"Continue refused: a match is being played, or may be (state '{continueState}'); Continue is never pressed in the match flow.";
        }

        // Either team's fixture on (or behind) today refuses; "no fixture" only counts for a team that says so itself.
        return FixtureRefusal(currentDate, contextFixture, "the current team") ?? FixtureRefusal(currentDate, ownFixture, "the user's own team");
    }

    private static string? FixtureRefusal(string? currentDate, FixtureDay fixture, string whose)
    {
        if (fixture.None)
        {
            return null;
        }

        var today = DayOf(currentDate);
        var next = DayOf(fixture.Date);

        if (today is null || next is null)
        {
            return $"Continue refused: the game didn't say today's date or the next fixture's date of {whose}, so match day can't be ruled out. Try again.";
        }

        // A fixture on today or already behind it is match day or incoherent: refused either way.
        return string.CompareOrdinal(today, next) >= 0
            ? $"Continue refused: today ({currentDate}) is match day or past the next fixture of {whose} ({fixture.Date}); Continue would start the match. "
              + "Press it in the game yourself."
            : null;
    }

    // The date part (yyyy-MM-dd) of what the game gave; null when it isn't one.
    private static string? DayOf(string? text)
    {
        return text is { Length: >= 10 }
               && System.DateTime.TryParseExact(text.AsSpan(0, 10), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                   System.Globalization.DateTimeStyles.None, out _)
            ? text[..10]
            : null;
    }

    // For a long write that carries the date it began on: a Continue pressed meanwhile advanced the game, so what is
    // left of the work may now be meant for another day. A date the game didn't give refuses (fails closed).
    public static string? DateChange(string? expectedDate, string? currentDate)
    {
        if (string.IsNullOrEmpty(expectedDate))
        {
            return null;
        }

        if (string.IsNullOrEmpty(currentDate))
        {
            return "The game didn't say today's date, so a write that began on " + expectedDate + " can't be checked. Try again.";
        }

        return string.Equals(expectedDate, currentDate, StringComparison.Ordinal)
            ? null
            : $"The game's date changed from {expectedDate} to {currentDate} while this was being applied (the game advanced); the rest was not written.";
    }
}

internal readonly record struct WriteVerdict(bool Allowed, string? Reason)
{
    public static WriteVerdict Allow() => new(true, null);

    public static WriteVerdict Refuse(string reason) => new(false, reason);
}
