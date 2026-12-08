using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Flow;
using FootballManager.Domain.Matches;
using FootballManager.Domain.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

/// <summary>continue_game's rules and loop against a scripted game: each stop condition, and the clicks never doubled.</summary>
public class ContinueGameTests
{
    private static readonly ContinueTimings Fast = new(
        TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(10));

    private static FlowSnapshot S(string date, string state = "CanContinue", int unread = 0, int must = 0, string? next = "2028-07-20", bool live = false)
    {
        return new FlowSnapshot
        {
            Date = DateOnly.Parse(date),
            State = state,
            Processing = false,
            Unread = unread,
            MustRespond = must,
            NextMatchDate = next is null ? null : DateOnly.Parse(next),
            NoFixture = next is null,
            LiveMatch = live
        };
    }

    // The game as a script: each click moves it to the next snapshot of the timeline, after some reads of Processing.
    private sealed class FakeFlow(params FlowSnapshot[] timeline) : IGameFlowClient
    {
        private int _index;
        private int _processing;

        public int Presses { get; private set; }
        public int ProcessingReads { get; set; }
        public bool IgnoresClicks { get; set; }
        public bool ProcessesForever { get; set; }
        public Exception? PressThrows { get; set; }
        public Action? OnPress { get; set; }
        public Exception? ReadThrows { get; set; }

        public Task<FlowSnapshot> ReadAsync(CancellationToken cancellationToken = default)
        {
            if (ReadThrows is { } failure)
            {
                throw failure;
            }

            if (ProcessesForever && Presses > 0 || _processing > 0)
            {
                _processing = Math.Max(0, _processing - 1);
                var busy = S(timeline[_index].Date!.Value.ToString("yyyy-MM-dd"), "Processing");
                busy.Processing = true;
                return Task.FromResult(busy);
            }

            return Task.FromResult(Copy(timeline[_index]));
        }

        public Task PressAsync(CancellationToken cancellationToken = default)
        {
            Presses++;
            OnPress?.Invoke();

            if (PressThrows is { } failure)
            {
                throw failure;
            }

            if (!IgnoresClicks && _index < timeline.Length - 1)
            {
                _index++;
            }

            _processing = ProcessingReads;
            return Task.CompletedTask;
        }

        private static FlowSnapshot Copy(FlowSnapshot s) => new()
        {
            SaveLoaded = s.SaveLoaded,
            Date = s.Date,
            State = s.State,
            Processing = s.Processing,
            Unread = s.Unread,
            MustRespond = s.MustRespond,
            NextMatchDate = s.NextMatchDate,
            NoFixture = s.NoFixture,
            LiveMatch = s.LiveMatch
        };
    }

    private static InboxMessage Message(int id, string title = "Mensagem") => new() { Id = id, Title = title };

    private static ContinueGameService Service(
        FakeFlow flow, IInboxGameClient? inbox = null, IMatchesGameClient? matches = null, Microsoft.Extensions.Logging.ILogger<ContinueGameService>? logger = null)
    {
        if (inbox is null)
        {
            inbox = Substitute.For<IInboxGameClient>();
            inbox.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs(Task.FromResult(new Inbox { Messages = [Message(100)], Total = 1 }));
        }

        if (matches is null)
        {
            matches = Substitute.For<IMatchesGameClient>();
            matches.GetFixturesAsync(default).ReturnsForAnyArgs(Task.FromResult(new TeamFixtures { TeamName = "Ituano" }));
        }

        return new ContinueGameService(flow, inbox, matches, logger, Fast);
    }

    private static async Task<ContinueRun> RunAsync(ContinueGameService service, string? until = null, string? date = null, int? max = null, bool apply = true)
    {
        var result = await service.ContinueAsync(until, date, max, apply);
        Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(e => e.Message)));
        return result.Value;
    }

    // ---- the dry run

    [Fact]
    public async Task A_dry_run_presses_nothing_and_says_it_would_press()
    {
        var flow = new FakeFlow(S("2028-07-11"), S("2028-07-12"));

        var run = await RunAsync(Service(flow), apply: false);

        Assert.Equal(0, flow.Presses);
        Assert.False(run.Applied);
        Assert.Equal(ContinueStop.None, run.StoppedBecause);
        Assert.Equal("1 Planned", run.Summary);
        Assert.Contains("30 time(s)", run.StopDetail);
        Assert.Equal(run.Before.Date, run.After.Date);
    }

    [Theory]
    [InlineData("Processing", ContinueStop.Busy)]
    [InlineData("Match", ContinueStop.MatchFlow)]
    [InlineData("TeamTalk", ContinueStop.MatchFlow)]
    [InlineData("Tactics", ContinueStop.MatchDay)]
    [InlineData("SubmitTeam", ContinueStop.MatchDay)]
    [InlineData("NeedAction", ContinueStop.NeedAction)]
    [InlineData("Disabled", ContinueStop.Blocked)]
    [InlineData("Training", ContinueStop.UnknownState)]
    [InlineData("SomethingNewFromAPatch", ContinueStop.UnknownState)]
    public async Task A_dry_run_in_a_state_it_would_not_press_in_says_why(string state, ContinueStop expected)
    {
        var flow = new FakeFlow(S("2028-07-11", state));

        var run = await RunAsync(Service(flow), apply: false);

        Assert.Equal(expected, run.StoppedBecause);
        Assert.Equal("No steps", run.Summary);
        Assert.Equal(0, flow.Presses);
    }

    [Fact]
    public async Task A_live_match_is_refused_even_in_CanContinue_at_the_opening_whistle()
    {
        var flow = new FakeFlow(S("2028-07-14", live: true));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.MatchFlow, run.StoppedBecause);
        Assert.Equal(0, flow.Presses);
    }

    [Fact]
    public async Task Without_a_save_nothing_is_pressed()
    {
        var snapshot = S("2028-07-11");
        snapshot.SaveLoaded = false;
        var flow = new FakeFlow(snapshot);

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.NoSave, run.StoppedBecause);
        Assert.Equal(0, flow.Presses);
    }

    [Theory]
    [InlineData("live")]
    [InlineData("must")]
    [InlineData("unread")]
    [InlineData("date")]
    [InlineData("processing")]
    [InlineData("fixture")]
    public async Task A_value_the_game_did_not_answer_fails_closed(string missing)
    {
        var snapshot = S("2028-07-11");
        switch (missing)
        {
            case "live": snapshot.LiveMatch = null; break;
            case "must": snapshot.MustRespond = null; break;
            case "unread": snapshot.Unread = null; break;
            case "date": snapshot.Date = null; break;
            case "processing": snapshot.Processing = null; break;
            default: snapshot.NextMatchDate = null; snapshot.NoFixture = false; break;
        }

        var flow = new FakeFlow(snapshot);

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.Unreadable, run.StoppedBecause);
        Assert.Equal(0, flow.Presses);
    }

    [Fact]
    public async Task A_game_that_cannot_be_reached_before_the_first_click_is_an_error()
    {
        var flow = new FakeFlow(S("2028-07-11")) { ReadThrows = new GameUnavailableException("closed") };

        var result = await Service(flow).ContinueAsync(null, null, null, true);

        Assert.True(result.HasError<GameUnavailableError>());
        Assert.Equal(0, flow.Presses);
    }

    // ---- stop conditions while advancing

    [Fact]
    public async Task It_stops_at_a_new_message_and_lists_it()
    {
        var flow = new FakeFlow(S("2028-07-11"), S("2028-07-12"), S("2028-07-13", "Messages", unread: 2));
        var inbox = Substitute.For<IInboxGameClient>();
        inbox.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs(
            Task.FromResult(new Inbox { Messages = [Message(100, "Antiga")], Total = 1 }),
            Task.FromResult(new Inbox { Messages = [Message(103, "Nova"), Message(102, "Nova 2"), Message(100, "Antiga")], Total = 3 }));

        var run = await RunAsync(Service(flow, inbox));

        Assert.Equal(ContinueStop.NewMessage, run.StoppedBecause);
        Assert.Equal(2, run.Presses);
        Assert.Equal("2 Done", run.Summary);
        Assert.Equal([102, 103], run.NewMessages.Select(m => m.Id));
        Assert.Equal(new DateOnly(2028, 7, 13), run.After.Date);
    }

    [Fact]
    public async Task Messages_already_unread_when_it_began_do_not_stop_it()
    {
        var flow = new FakeFlow(S("2028-07-11", unread: 3), S("2028-07-12", unread: 3), S("2028-07-13", unread: 3));

        var run = await RunAsync(Service(flow), max: 2);

        Assert.Equal(ContinueStop.MaxPresses, run.StoppedBecause);
        Assert.Equal(2, run.Presses);
    }

    [Fact]
    public async Task It_stops_without_pressing_when_a_message_needs_an_answer()
    {
        var flow = new FakeFlow(S("2028-07-11", must: 1), S("2028-07-12"));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.MustRespond, run.StoppedBecause);
        Assert.Equal(0, flow.Presses);
        Assert.Contains("reply_to_message", run.StopDetail);
    }

    [Fact]
    public async Task It_stops_when_a_click_brings_a_message_that_needs_an_answer()
    {
        var flow = new FakeFlow(S("2028-07-11"), S("2028-07-12", "NextUnreadMessage", unread: 1, must: 1));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.MustRespond, run.StoppedBecause);
        Assert.Equal(1, run.Presses);
    }

    [Fact]
    public async Task Until_next_event_stops_on_the_eve_of_a_match_and_never_presses_into_match_day()
    {
        var flow = new FakeFlow(S("2028-07-17", next: "2028-07-20"), S("2028-07-18", next: "2028-07-20"), S("2028-07-19", next: "2028-07-20"), S("2028-07-20", next: "2028-07-20"));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.MatchEve, run.StoppedBecause);
        Assert.Equal(2, flow.Presses);
        Assert.Equal(new DateOnly(2028, 7, 19), run.After.Date);
    }

    [Fact]
    public async Task Until_next_match_also_stops_on_the_eve()
    {
        var flow = new FakeFlow(S("2028-07-18"), S("2028-07-19"), S("2028-07-20"));

        var run = await RunAsync(Service(flow), "next_match");

        Assert.Equal(ContinueStop.MatchEve, run.StoppedBecause);
        Assert.Equal(1, flow.Presses);
    }

    [Fact]
    public async Task Next_step_presses_once_even_from_the_eve_and_then_match_day_is_refused()
    {
        var flow = new FakeFlow(S("2028-07-19"), S("2028-07-20"), S("2028-07-21"));
        var service = Service(flow);

        var first = await RunAsync(service, "next_step");
        Assert.Equal(ContinueStop.MatchDay, first.StoppedBecause);
        Assert.Equal(1, flow.Presses);
        Assert.Equal("1 Done", first.Summary);

        var again = await RunAsync(service, "next_step");
        Assert.Equal(ContinueStop.MatchDay, again.StoppedBecause);
        Assert.Equal(1, flow.Presses);
    }

    [Fact]
    public async Task On_match_day_nothing_is_pressed_whatever_the_until()
    {
        foreach (var until in new[] { "next_step", "next_event", "next_match", "date" })
        {
            var flow = new FakeFlow(S("2028-07-20"), S("2028-07-21"));

            var run = await RunAsync(Service(flow), until, until == "date" ? "2028-07-25" : null);

            Assert.Equal(ContinueStop.MatchDay, run.StoppedBecause);
            Assert.Equal(0, flow.Presses);
        }
    }

    [Fact]
    public async Task Until_date_stops_at_the_date_and_may_pass_the_eve()
    {
        var flow = new FakeFlow(S("2028-07-18"), S("2028-07-19"), S("2028-07-20"));

        var run = await RunAsync(Service(flow), "date", "2028-07-20");

        // The eve doesn't stop a dated run; match day does, and the date was reached there too.
        Assert.Equal(2, flow.Presses);
        Assert.Equal(new DateOnly(2028, 7, 20), run.After.Date);
        Assert.True(run.StoppedBecause is ContinueStop.TargetDate or ContinueStop.MatchDay);
    }

    [Fact]
    public async Task Until_date_stops_at_the_target_when_no_match_is_near()
    {
        var flow = new FakeFlow(S("2028-07-11", next: null), S("2028-07-12", next: null), S("2028-07-13", next: null), S("2028-07-14", next: null));

        var run = await RunAsync(Service(flow), "date", "2028-07-13");

        Assert.Equal(ContinueStop.TargetDate, run.StoppedBecause);
        Assert.Equal(2, flow.Presses);
    }

    [Fact]
    public async Task It_stops_at_the_cap_on_clicks()
    {
        var flow = new FakeFlow(S("2028-07-01", next: null), S("2028-07-02", next: null), S("2028-07-03", next: null), S("2028-07-04", next: null));

        var run = await RunAsync(Service(flow), max: 3);

        Assert.Equal(ContinueStop.MaxPresses, run.StoppedBecause);
        Assert.Equal(3, flow.Presses);
        Assert.Equal("3 Done", run.Summary);
    }

    [Fact]
    public async Task It_stops_when_the_flow_lands_in_a_state_it_does_not_know()
    {
        var flow = new FakeFlow(S("2028-07-11"), S("2028-07-12", "Training"));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.UnknownState, run.StoppedBecause);
        Assert.Equal(1, flow.Presses);
    }

    [Fact]
    public async Task It_walks_the_continue_flow_screens_it_knows()
    {
        var flow = new FakeFlow(
            S("2028-07-11"), S("2028-07-12", "Messages"), S("2028-07-12", "Fixtures"), S("2028-07-12", "Results"), S("2028-07-13", "CanContinue"),
            S("2028-07-14", "NeedAction"));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.NeedAction, run.StoppedBecause);
        Assert.Equal(5, flow.Presses);
    }

    // ---- waiting for the game, and never clicking twice

    [Fact]
    public async Task It_waits_for_processing_to_end_before_it_decides_and_clicks_again()
    {
        var flow = new FakeFlow(S("2028-07-11"), S("2028-07-12"), S("2028-07-13")) { ProcessingReads = 5 };

        var run = await RunAsync(Service(flow), max: 2);

        Assert.Equal(2, flow.Presses);
        Assert.Equal(ContinueStop.MaxPresses, run.StoppedBecause);
        Assert.Equal(new DateOnly(2028, 7, 13), run.After.Date);
    }

    [Fact]
    public async Task A_click_that_shows_no_effect_is_not_repeated()
    {
        var flow = new FakeFlow(S("2028-07-11"), S("2028-07-12")) { IgnoresClicks = true };

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.NoEffect, run.StoppedBecause);
        Assert.Equal(1, flow.Presses);
        Assert.Equal("1 Unknown", run.Summary);
    }

    [Fact]
    public async Task A_game_that_keeps_processing_is_waited_for_with_a_deadline_and_not_clicked_again()
    {
        var flow = new FakeFlow(S("2028-07-11"), S("2028-07-12")) { ProcessesForever = true };

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.ProcessingTimeout, run.StoppedBecause);
        Assert.Equal(1, flow.Presses);
        Assert.Equal("1 Unknown", run.Summary);
    }

    [Fact]
    public async Task A_game_that_stops_answering_after_a_click_counts_as_processing()
    {
        var flow = new FakeFlow(S("2028-07-11"), S("2028-07-12"));
        flow.OnPress = () => flow.ReadThrows = new GameUnavailableException("busy");

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.ProcessingTimeout, run.StoppedBecause);
        Assert.Equal(1, flow.Presses);
    }

    [Fact]
    public async Task A_refused_click_fails_the_step_and_stops()
    {
        var flow = new FakeFlow(S("2028-07-11"), S("2028-07-12")) { PressThrows = new GameRejectedException("A match is being played.") };

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.Refused, run.StoppedBecause);
        Assert.Equal("1 Failed", run.Summary);
        Assert.Contains("A match is being played.", run.Notes.Single());
        Assert.Equal(1, flow.Presses);
    }

    [Fact]
    public async Task A_cancelled_request_stops_between_clicks()
    {
        using var cts = new CancellationTokenSource();
        var flow = new FakeFlow(S("2028-07-01", next: null), S("2028-07-02", next: null), S("2028-07-03", next: null)) { OnPress = cts.Cancel };

        var result = await Service(flow).ContinueAsync(null, null, 5, true, cts.Token);

        Assert.Equal(ContinueStop.Cancelled, result.Value.StoppedBecause);
        Assert.Equal(1, flow.Presses);
        Assert.Equal("1 Done", result.Value.Summary);
    }

    // ---- a plan token's step, validation, results

    [Fact]
    public async Task An_apply_whose_flow_changed_since_the_dry_run_presses_nothing()
    {
        var flow = new FakeFlow(S("2028-07-11"), S("2028-07-12"));
        var service = Service(flow);

        var dry = await RunAsync(service, apply: false);
        var result = await service.ContinueAsync(null, null, null, true, planMatches: key => key == dry.StepKey + "x");

        Assert.True(result.HasError<PlanChangedError>());
        Assert.Equal(0, flow.Presses);

        var accepted = await service.ContinueAsync(null, null, null, true, planMatches: key => key == dry.StepKey);
        Assert.True(accepted.IsSuccess);
        Assert.Equal(1, flow.Presses > 0 ? 1 : 0);
    }

    [Fact]
    public async Task The_step_key_changes_with_the_request_and_with_the_game()
    {
        var a = ContinueRules.KeyOf(S("2028-07-11"), ContinueUntil.NextEvent, null, 30);

        Assert.NotEqual(a, ContinueRules.KeyOf(S("2028-07-11"), ContinueUntil.NextEvent, null, 10));
        Assert.NotEqual(a, ContinueRules.KeyOf(S("2028-07-11"), ContinueUntil.NextStep, null, 30));
        Assert.NotEqual(a, ContinueRules.KeyOf(S("2028-07-12"), ContinueUntil.NextEvent, null, 30));
        Assert.NotEqual(a, ContinueRules.KeyOf(S("2028-07-11", unread: 1), ContinueUntil.NextEvent, null, 30));
        Assert.Equal(a, ContinueRules.KeyOf(S("2028-07-11"), ContinueUntil.NextEvent, null, 30));
    }

    [Theory]
    [InlineData("tomorrow", null, null, "until")]
    [InlineData("date", null, null, "date")]
    [InlineData("date", "11/07/2028", null, "date")]
    [InlineData("next_event", "2028-07-20", null, "date")]
    [InlineData("next_event", null, 0, "maxPresses")]
    [InlineData("next_event", null, 101, "maxPresses")]
    [InlineData("date", "2029-07-20", null, "date")]
    public async Task A_bad_request_is_refused_before_anything_is_pressed(string until, string? date, int? max, string field)
    {
        var flow = new FakeFlow(S("2028-07-11"), S("2028-07-12"));

        var result = await Service(flow).ContinueAsync(until, date, max, true);

        Assert.Contains(result.Errors.OfType<ValidationError>(), error => error.PropertyName == field);
        Assert.Equal(0, flow.Presses);
    }

    [Fact]
    public async Task Results_played_in_the_days_advanced_are_listed()
    {
        var flow = new FakeFlow(S("2028-07-11", next: null), S("2028-07-13", next: null));
        var matches = Substitute.For<IMatchesGameClient>();
        matches.GetFixturesAsync(default).ReturnsForAnyArgs(Task.FromResult(new TeamFixtures
        {
            TeamName = "Ituano",
            Fixtures =
            [
                Played("2028-07-09"), Played("2028-07-12"), Played("2028-07-14"),
                new MatchSummary { Date = new DateOnly(2028, 7, 13), IsPlayed = false, Home = new MatchSide { TeamId = 1, TeamName = "A" }, Away = new MatchSide { TeamId = 2, TeamName = "B" }, TeamId = 1 }
            ]
        }));

        var run = await RunAsync(Service(flow, matches: matches), max: 1);

        Assert.Equal([new DateOnly(2028, 7, 12)], run.Results.Select(match => match.Date));
    }

    private static MatchSummary Played(string date) => new()
    {
        Date = DateOnly.Parse(date),
        IsPlayed = true,
        TeamId = 1,
        Home = new MatchSide { TeamId = 1, TeamName = "Ituano", Goals = 2 },
        Away = new MatchSide { TeamId = 2, TeamName = "Rival", Goals = 1 }
    };

    [Fact]
    public async Task What_could_not_be_read_afterwards_becomes_a_note_not_a_failure()
    {
        var flow = new FakeFlow(S("2028-07-11", next: null), S("2028-07-12", next: null));
        var matches = Substitute.For<IMatchesGameClient>();
        matches.GetFixturesAsync(default).ThrowsForAnyArgs(new GameUnavailableException("busy"));

        var run = await RunAsync(Service(flow, matches: matches), max: 1);

        Assert.Equal(ContinueStop.MaxPresses, run.StoppedBecause);
        Assert.Contains(run.Notes, note => note.Contains("results"));
    }

    // ---- the rules by themselves

    [Fact]
    public void Busy_games_are_waited_for_never_pressed()
    {
        foreach (var state in new[] { "Processing", "Saving", "NeedHumanManagerAndSaving", "Waiting" })
        {
            var verdict = ContinueRules.Decide(S("2028-07-11", state), ContinueUntil.NextEvent, null, 30, 0, 0);

            Assert.Equal(ContinueAction.Wait, verdict.Action);
        }

        var processing = S("2028-07-11");
        processing.Processing = true;
        Assert.Equal(ContinueAction.Wait, ContinueRules.Decide(processing, ContinueUntil.NextEvent, null, 30, 0, 0).Action);
    }

    [Fact]
    public void The_match_flow_states_seen_live_are_never_pressed_in()
    {
        foreach (var state in new[] { "Match", "TeamTalk", "StepOntoThePitch", "WarmUp", "MatchLoading", "SecondHalf", "FullTimeTeamTalk", "LeaveMatch" })
        {
            var verdict = ContinueRules.Decide(S("2028-07-11", state, live: true), ContinueUntil.NextStep, null, 1, 0, 0);

            Assert.Equal(ContinueStop.MatchFlow, verdict.Reason);
        }
    }

    [Fact]
    public void Every_state_the_tool_presses_in_is_one_the_plugin_lets_a_write_through_in()
    {
        // The plugin's guard is the second line: a state the tool presses in must be on its allow-list, or every click would be refused.
        string[] pluginAllowed =
        [
            "CanContinue", "NeedAction", "NextUnreadMessage", "Messages", "Tactics", "TeamNews", "SubmitTeam", "SquadNumbers",
            "PenaltyTakers", "Training", "Fixtures", "Results", "CompetitionHub", "CompetitionOverview", "TransferHub", "DataHub",
            "NewsForYou", "NewsAggregator", "AroundTheWorld", "ManagerVacancies", "YouthSetup"
        ];

        Assert.All(ContinueRules.PressStates, state => Assert.Contains(state, pluginAllowed));
        Assert.Empty(ContinueRules.PressStates.Intersect(ContinueRules.PreMatchStates));
        Assert.Empty(ContinueRules.PressStates.Intersect(ContinueRules.MatchFlowStates));
    }
}
