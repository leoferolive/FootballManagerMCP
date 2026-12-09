using FootballManager.Plugin.Writes;

namespace FootballManager.Tests;

// The plugin's write rule: the decision table the guard and /write-check share (the file is compiled into this project).
public class WriteRulesTests
{
    [Theory]
    [InlineData(true, null, true)]
    [InlineData(null, true, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(false, null, null)]
    [InlineData(null, false, null)]
    [InlineData(null, null, null)]
    public void A_live_match_is_any_true_signal_and_unknown_without_one(bool? fixtureLive, bool? duringMatch, bool? expected)
    {
        Assert.Equal(expected, WriteRules.CombineLive(fixtureLive, duringMatch));
    }

    // #17: while processing the game never answers the next fixture's flag, and the read used to wait the whole 3 s for it.
    [Theory]
    [InlineData("Processing", true, false, 150, true)]
    [InlineData("Processing", false, false, 150, false)]
    [InlineData("Processing", false, false, 2000, true)]
    [InlineData("Match", true, false, 100, true)]
    [InlineData("CanContinue", true, false, 150, false)]
    [InlineData("CanContinue", true, true, 150, true)]
    [InlineData("CanContinue", false, true, 2000, true)]
    [InlineData(null, true, false, 2500, false)]
    public void The_fixtures_flag_is_not_waited_for_in_a_state_that_refuses_anyway(
        string? state, bool duringReceived, bool fixtureReceived, long elapsedMs, bool done)
    {
        Assert.Equal(done, WriteRules.LiveReadsDone(state, duringReceived, fixtureReceived, elapsedMs, 2000));
    }

    [Fact]
    public void A_read_that_ended_without_a_live_answer_is_not_called_answered()
    {
        // Processing, the fixture's flag never came and IsDuringMatch said false: liveMatch null, so not "answered".
        var live = WriteRules.Resolve(null, false);
        Assert.Null(live.Live);
        Assert.False(WriteRules.DuringAnswered(live));
        Assert.False(WriteRules.Evaluate(true, "Processing", live.Live, live.DuringUnanswered).Allowed);

        Assert.False(WriteRules.DuringAnswered(WriteRules.Resolve(false, null)));
        Assert.True(WriteRules.DuringAnswered(WriteRules.Resolve(null, true)));
        Assert.True(WriteRules.DuringAnswered(WriteRules.Resolve(false, false)));
    }

    // The case seen live (MatchLoading was refused anyway): only IsDuringMatch knew the match was on.
    [Fact]
    public void A_match_only_IsDuringMatch_knows_about_refuses_and_is_caught_when_revalidating()
    {
        var live = WriteRules.CombineLive(false, true);

        Assert.False(WriteRules.Evaluate(true, "CanContinue", live, false).Allowed);
        Assert.NotNull(WriteRules.Revalidate("CanContinue", live, "2028-07-11", "2028-07-11", false));
    }

    [Theory]
    [InlineData("Tactics")]
    [InlineData("TeamNews")]
    [InlineData("SubmitTeam")]
    [InlineData("SquadNumbers")]
    [InlineData("PenaltyTakers")]
    [InlineData("Training")]
    [InlineData("NeedAction")]
    [InlineData("NextUnreadMessage")]
    [InlineData("TransferHub")]
    [InlineData("Processing")]
    [InlineData("SomethingNewInFM28")]
    public void Without_an_IsDuringMatch_answer_everything_but_the_vetted_idle_states_is_refused(string state)
    {
        var live = WriteRules.Resolve(false, null);

        Assert.True(live.DuringUnanswered);
        var verdict = WriteRules.Evaluate(true, state, live.Live, live.DuringUnanswered);
        Assert.False(verdict.Allowed);
        Assert.NotNull(WriteRules.Revalidate(state, live.Live, "d", "d", live.DuringUnanswered));
    }

    [Theory]
    [InlineData("Tactics")]
    [InlineData("TransferHub")]
    public void The_refusal_for_an_unanswered_IsDuringMatch_says_so(string state)
    {
        var verdict = WriteRules.Evaluate(true, state, false, true);

        Assert.Contains("IsDuringMatch", verdict.Reason);
        Assert.Contains(state, verdict.Reason);
    }

    [Theory]
    [InlineData("Messages")]
    [InlineData("Fixtures")]
    [InlineData("Results")]
    public void Without_an_IsDuringMatch_answer_the_vetted_idle_states_go_through(string state)
    {
        var live = WriteRules.Resolve(false, null);

        Assert.True(WriteRules.Evaluate(true, state, live.Live, live.DuringUnanswered).Allowed);
        Assert.Null(WriteRules.Revalidate(state, live.Live, "d", "d", live.DuringUnanswered));
    }

    // The opening whistle seen live (2026-12-07 17:55:00): State=CanContinue with IsDuringMatch=true, read in 978 ms.
    [Fact]
    public void CanContinue_with_IsDuringMatch_true_is_a_live_match_and_refuses_writes()
    {
        var signal = WriteRules.Resolve(null, true);

        Assert.Equal(true, signal.Live);
        Assert.False(WriteRules.Evaluate(true, "CanContinue", signal.Live, signal.DuringUnanswered).Allowed);
        Assert.Contains("match is being played", WriteRules.Evaluate(true, "CanContinue", signal.Live, signal.DuringUnanswered).Reason);
        Assert.NotNull(WriteRules.Revalidate("CanContinue", signal.Live, "d", "d", signal.DuringUnanswered));
    }

    // The same whistle if IsDuringMatch times out: a fixture is ahead, so CanContinue can't be taken as idle.
    [Fact]
    public void CanContinue_at_the_whistle_with_IsDuringMatch_timed_out_is_refused_with_its_own_reason()
    {
        var signal = WriteRules.Resolve(false, null);

        var verdict = WriteRules.Evaluate(true, "CanContinue", signal.Live, signal.DuringUnanswered, signal.NoFixture);

        Assert.False(verdict.Allowed);
        Assert.Contains("didn't say in time", verdict.Reason);
        Assert.NotNull(WriteRules.Revalidate("CanContinue", signal.Live, "d", "d", signal.DuringUnanswered, signal.NoFixture));
    }

    [Fact]
    public void CanContinue_with_IsDuringMatch_timed_out_goes_through_only_with_no_fixture_ahead()
    {
        var signal = WriteRules.Resolve(false, null, noFixture: true);

        Assert.True(WriteRules.Evaluate(true, "CanContinue", signal.Live, signal.DuringUnanswered, signal.NoFixture).Allowed);
        Assert.Null(WriteRules.Revalidate("CanContinue", signal.Live, "d", "d", signal.DuringUnanswered, signal.NoFixture));
    }

    // States and values read live, every 2 s through a match day.
    [Theory]
    [InlineData("CanContinue", false)]
    [InlineData("Messages", false)]
    [InlineData("Fixtures", false)]
    [InlineData("Results", false)]
    [InlineData("NeedAction", false)]
    [InlineData("SubmitTeam", false)]
    [InlineData("Match", true)]
    [InlineData("TeamTalk", true)]
    [InlineData("StepOntoThePitch", true)]
    [InlineData("MatchLoading", true)]
    [InlineData("SecondHalf", true)]
    [InlineData("FullTimeTeamTalk", true)]
    [InlineData("LeaveMatch", true)]
    [InlineData("CanContinue", true)]
    public void The_states_and_IsDuringMatch_values_seen_live_decide_as_expected(string state, bool isDuringMatch)
    {
        var signal = WriteRules.Resolve(false, isDuringMatch);
        var verdict = WriteRules.Evaluate(true, state, signal.Live, signal.DuringUnanswered);

        Assert.Equal(isDuringMatch, signal.Live);
        Assert.Equal(!isDuringMatch && WriteRules.AllowedStates.Contains(state), verdict.Allowed);
    }

    [Fact]
    public void An_unknown_fixture_flag_without_IsDuringMatch_stays_unknown_and_a_true_still_wins()
    {
        Assert.Equal(new WriteRules.LiveSignal(null, false), WriteRules.Resolve(null, null));
        Assert.Equal(new WriteRules.LiveSignal(true, false), WriteRules.Resolve(true, null));
        Assert.Equal(new WriteRules.LiveSignal(false, false), WriteRules.Resolve(false, false));
    }

    [Theory]
    [InlineData("CanContinue")]
    [InlineData("NeedAction")]
    [InlineData("NextUnreadMessage")]
    [InlineData("Messages")]
    [InlineData("Tactics")]
    [InlineData("TeamNews")]
    [InlineData("SubmitTeam")]
    [InlineData("SquadNumbers")]
    [InlineData("PenaltyTakers")]
    [InlineData("Training")]
    [InlineData("Fixtures")]
    [InlineData("Results")]
    [InlineData("CompetitionHub")]
    [InlineData("CompetitionOverview")]
    [InlineData("TransferHub")]
    [InlineData("DataHub")]
    [InlineData("NewsForYou")]
    [InlineData("NewsAggregator")]
    [InlineData("AroundTheWorld")]
    [InlineData("ManagerVacancies")]
    [InlineData("YouthSetup")]
    public void Idle_career_screens_let_a_change_through(string state)
    {
        Assert.True(WriteRules.Evaluate(true, state, false, false).Allowed);
    }

    // Every other value of the game's ContinueFlowState (FM 27.1.1).
    [Theory]
    [InlineData("Processing")]
    [InlineData("Saving")]
    [InlineData("NeedHumanManagerAndSaving")]
    [InlineData("Waiting")]
    [InlineData("Disabled")]
    [InlineData("MatchLoading")]
    [InlineData("StepOntoThePitch")]
    [InlineData("WarmUp")]
    [InlineData("TeamTalk")]
    [InlineData("Match")]
    [InlineData("AttendMatch")]
    [InlineData("SecondHalf")]
    [InlineData("ExtraTime")]
    [InlineData("Penalties")]
    [InlineData("FullTimeTeamTalk")]
    [InlineData("PostMatchReaction")]
    [InlineData("TunnelInterview")]
    [InlineData("PressConference")]
    [InlineData("LeaveMatch")]
    [InlineData("LatestScores")]
    [InlineData("FullTimeMatchReport")]
    [InlineData("OnHoliday")]
    [InlineData("AddingHumanManager")]
    [InlineData("NeedHumanManager")]
    [InlineData("Portal")]
    public void Processing_saving_and_match_flow_states_are_refused_with_the_state_named(string state)
    {
        var verdict = WriteRules.Evaluate(true, state, false, false);

        Assert.False(verdict.Allowed);
        Assert.Contains($"'{state}'", verdict.Reason);
    }

    // Pins the exact list: adding or removing a state is a decision, taken here on purpose.
    [Fact]
    public void The_allow_list_is_exactly_this()
    {
        Assert.True(WriteRules.AllowedStates.SetEquals(
        [
            "CanContinue", "NeedAction", "NextUnreadMessage", "Messages", "Tactics", "TeamNews", "SubmitTeam", "SquadNumbers",
            "PenaltyTakers", "Training", "Fixtures", "Results", "CompetitionHub", "CompetitionOverview", "TransferHub", "DataHub",
            "NewsForYou", "NewsAggregator", "AroundTheWorld", "ManagerVacancies", "YouthSetup"
        ]));
    }

    [Fact]
    public void A_state_a_patch_adds_is_refused_by_default()
    {
        var verdict = WriteRules.Evaluate(true, "SomethingNewInFM28", false, false);

        Assert.False(verdict.Allowed);
        Assert.Contains("SomethingNewInFM28", verdict.Reason);
    }

    [Fact]
    public void The_allow_list_is_case_sensitive()
    {
        Assert.False(WriteRules.Evaluate(true, "cancontinue", false, false).Allowed);
    }

    [Fact]
    public void No_save_has_its_own_message_whatever_else_was_read()
    {
        var verdict = WriteRules.Evaluate(false, "CanContinue", false, false);

        Assert.False(verdict.Allowed);
        Assert.Contains("No save is loaded", verdict.Reason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void An_unanswered_state_fails_closed(string? state)
    {
        var verdict = WriteRules.Evaluate(true, state, false, false);

        Assert.False(verdict.Allowed);
        Assert.Contains("didn't say what it is doing", verdict.Reason);
    }

    [Fact]
    public void A_live_match_still_refuses_in_an_allowed_state()
    {
        var verdict = WriteRules.Evaluate(true, "CanContinue", true, false);

        Assert.False(verdict.Allowed);
        Assert.Contains("A match is being played", verdict.Reason);
    }

    [Fact]
    public void An_unknown_live_match_fails_closed()
    {
        var verdict = WriteRules.Evaluate(true, "CanContinue", null, false);

        Assert.False(verdict.Allowed);
        Assert.Contains("didn't say whether a match", verdict.Reason);
    }

    [Fact]
    public void An_unchanged_date_or_no_expected_date_is_fine()
    {
        Assert.Null(WriteRules.DateChange("2028-07-11", "2028-07-11"));
        Assert.Null(WriteRules.DateChange(null, "2028-07-12"));
        Assert.Null(WriteRules.DateChange("", null));
    }

    [Fact]
    public void A_changed_date_stops_the_write_naming_both_days()
    {
        var reason = WriteRules.DateChange("2028-07-11", "2028-07-12");

        Assert.Contains("2028-07-11", reason);
        Assert.Contains("2028-07-12", reason);
    }

    [Fact]
    public void An_expected_date_with_no_current_date_fails_closed()
    {
        Assert.NotNull(WriteRules.DateChange("2028-07-11", null));
    }

    // The check repeated at the moment of the write (the plugin's WriteLatch.Verify): a Continue clicked between the
    // guard and the write.
    [Fact]
    public void Revalidate_lets_the_write_through_while_nothing_changed()
    {
        Assert.Null(WriteRules.Revalidate("Tactics", false, "2028-07-11", "2028-07-11", false));
    }

    [Theory]
    [InlineData("Processing")]
    [InlineData("Saving")]
    [InlineData("MatchLoading")]
    [InlineData(null)]
    public void Revalidate_stops_the_write_when_the_continue_state_left_the_allow_list(string? state)
    {
        var reason = WriteRules.Revalidate(state, false, "2028-07-11", "2028-07-11", false);

        Assert.NotNull(reason);
        Assert.Contains("nothing was written", reason);
    }

    [Fact]
    public void Revalidate_stops_the_write_when_a_match_started()
    {
        Assert.Contains("match", WriteRules.Revalidate("Tactics", true, "2028-07-11", "2028-07-11", false));
        Assert.NotNull(WriteRules.Revalidate("Tactics", null, "2028-07-11", "2028-07-11", false));
    }

    [Fact]
    public void Revalidate_stops_the_write_when_the_date_moved_or_is_unknown()
    {
        var moved = WriteRules.Revalidate("CanContinue", false, "2028-07-11", "2028-07-12", false);

        Assert.Contains("2028-07-12", moved);
        Assert.NotNull(WriteRules.Revalidate("CanContinue", false, "2028-07-11", null, false));
    }

    [Fact]
    public void Revalidate_checks_the_state_before_the_date()
    {
        Assert.Contains("Processing", WriteRules.Revalidate("Processing", false, "2028-07-11", "2028-07-12", false));
    }
}

// The /continue rule on top of the allow-list: never into the match.
public class ContinueRefusalTests
{
    private static string? Refusal(string? state, bool? live, string? today, string? next, bool none = false, string? expect = null, string? ownNext = null, bool ownNone = false)
    {
        // By default the user's own team has the same fixture as the context team.
        return WriteRules.ContinueRefusal(
            state, live, today, new WriteRules.FixtureDay(next, none), new WriteRules.FixtureDay(ownNext ?? next, ownNone || none && ownNext is null), expect);
    }

    [Theory]
    [InlineData("Tactics")]
    [InlineData("TeamNews")]
    [InlineData("SubmitTeam")]
    [InlineData("SquadNumbers")]
    [InlineData("PenaltyTakers")]
    public void Pre_match_states_are_refused_but_stay_allowed_for_other_writes(string state)
    {
        Assert.Contains("before the match", Refusal(state, false, "2028-07-10", "2028-07-15"));
        Assert.True(WriteRules.Evaluate(true, state, false, false).Allowed);
    }

    [Theory]
    [InlineData("Tactics")]
    [InlineData("SubmitTeam")]
    public void Pre_match_states_are_refused_with_no_fixture_too(string state)
    {
        Assert.Contains("before the match", Refusal(state, false, null, null, none: true));
    }

    [Theory]
    [InlineData("Tactics")]
    [InlineData("SubmitTeam")]
    public void Pre_match_states_are_refused_even_when_expectState_matches(string state)
    {
        Assert.Contains("before the match", Refusal(state, false, "2028-07-10", "2028-07-15", expect: state));
    }

    [Theory]
    [InlineData("MatchLoading")]
    [InlineData("Match")]
    [InlineData("Processing")]
    [InlineData("Unknown")]
    public void Match_and_unknown_states_are_refused(string state)
    {
        Assert.NotNull(Refusal(state, false, "2028-07-10", "2028-07-15"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void A_live_or_unknown_match_is_refused_even_in_CanContinue(bool? live)
    {
        Assert.NotNull(Refusal("CanContinue", live, "2028-07-10", "2028-07-15"));
    }

    [Theory]
    [InlineData("2028-07-14", false)] // D-1: allowed
    [InlineData("2028-07-15", true)]  // D0: match day
    [InlineData("2028-07-16", true)]  // D+1: a fixture behind today is incoherent
    public void Only_the_day_before_the_fixture_is_let_through(string today, bool refused)
    {
        Assert.Equal(refused, Refusal("CanContinue", false, today, "2028-07-15") is not null);
    }

    [Fact]
    public void A_date_with_a_time_part_still_matches()
    {
        Assert.NotNull(Refusal("CanContinue", false, "2028-07-15T08:00:00", "2028-07-15"));
    }

    [Theory]
    [InlineData(null, "2028-07-15")]
    [InlineData("2028-07-10", null)]
    [InlineData("junk", "2028-07-15")]
    [InlineData("2028-07-10", "junk")]
    public void An_unanswered_date_fails_closed(string? today, string? next)
    {
        Assert.Contains("can't be ruled out", Refusal("CanContinue", false, today, next));
    }

    [Fact]
    public void Another_day_is_let_through()
    {
        Assert.Null(Refusal("CanContinue", false, "2028-07-10", "2028-07-15"));
        Assert.Null(Refusal("Messages", false, "2028-07-10", "2028-07-15"));
    }

    [Fact]
    public void No_fixture_is_not_match_day_even_without_dates()
    {
        Assert.Null(Refusal("CanContinue", false, null, null, none: true));
    }

    // Another tool switched Human.Team: the context team has no fixture, but the user's own team plays today.
    [Fact]
    public void The_own_teams_match_day_refuses_even_when_the_context_team_has_no_fixture()
    {
        var reason = WriteRules.ContinueRefusal(
            "CanContinue", false, "2028-07-15", new WriteRules.FixtureDay(null, true), new WriteRules.FixtureDay("2028-07-15", false));

        Assert.Contains("own team", reason);
    }

    [Fact]
    public void The_context_teams_match_day_refuses_even_when_the_own_team_is_idle()
    {
        var reason = WriteRules.ContinueRefusal(
            "CanContinue", false, "2028-07-15", new WriteRules.FixtureDay("2028-07-15", false), new WriteRules.FixtureDay("2028-07-20", false));

        Assert.Contains("current team", reason);
    }

    [Fact]
    public void An_unanswered_own_fixture_fails_closed_unless_the_own_team_has_none()
    {
        var none = new WriteRules.FixtureDay(null, true);

        Assert.NotNull(WriteRules.ContinueRefusal("CanContinue", false, "2028-07-10", none, new WriteRules.FixtureDay(null, false)));
        Assert.Null(WriteRules.ContinueRefusal("CanContinue", false, "2028-07-10", none, none));
    }

    [Fact]
    public void Expect_state_must_match_and_has_its_own_message()
    {
        var reason = Refusal("CanContinue", false, "2028-07-10", "2028-07-15", expect: "Messages");

        Assert.Contains("expected the state 'Messages'", reason);
        Assert.Null(Refusal("CanContinue", false, "2028-07-10", "2028-07-15", expect: "CanContinue"));
    }

    [Fact]
    public void An_unanswered_state_is_refused()
    {
        Assert.NotNull(Refusal(null, false, "2028-07-10", "2028-07-15"));
    }

    [Theory]
    [InlineData("CanContinue", null, true)]
    [InlineData("Messages", "Messages", true)]
    [InlineData("Processing", null, false)]
    [InlineData("Match", null, false)]
    [InlineData("Tactics", null, false)]
    [InlineData("SubmitTeam", null, false)]
    [InlineData("CanContinue", "Messages", false)]
    public void The_fixture_dates_are_only_waited_for_when_the_state_alone_doesnt_refuse(string state, string? expect, bool matters)
    {
        Assert.Equal(matters, WriteRules.FixtureDatesMatter(state, expect));
    }

    // In an allowed state the fixture dates are still waited for (the #17 shortcut must not drop them).
    [Theory]
    [InlineData(false, false, false, false, 100, false)] // nothing answered yet
    [InlineData(true, false, false, false, 100, false)]  // only the context team's date
    [InlineData(false, false, true, false, 100, false)]  // only the own team's date
    [InlineData(true, false, true, false, 100, true)]    // both dates
    [InlineData(false, true, true, false, 100, true)]    // context says no fixture, own answered
    [InlineData(true, false, false, true, 100, true)]    // own says no fixture
    [InlineData(false, false, false, false, 2000, true)] // deadline: the missing date refuses later
    public void An_allowed_state_still_waits_for_the_fixture_dates(bool ctx, bool ctxNone, bool own, bool ownNone, long elapsed, bool done)
    {
        Assert.Equal(done, WriteRules.FixtureDatesDone(true, "CanContinue", null, ctx, ctxNone, own, ownNone, elapsed, 2000));
    }

    [Theory]
    [InlineData("Processing")]
    [InlineData("Tactics")]
    public void A_refusing_state_does_not_wait_for_the_fixture_dates(string state)
    {
        Assert.True(WriteRules.FixtureDatesDone(true, state, null, false, false, false, false, 0, 2000));
    }

    [Fact]
    public void Without_continue_the_fixture_dates_are_not_waited_for()
    {
        Assert.True(WriteRules.FixtureDatesDone(false, "CanContinue", null, false, false, false, false, 0, 2000));
    }
}
