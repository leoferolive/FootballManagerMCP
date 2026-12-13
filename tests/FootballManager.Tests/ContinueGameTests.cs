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
    // The real timings, on a virtual clock: nothing here waits for real, and nothing depends on how fast the machine is.
    private static readonly ContinueTimings Real = ContinueTimings.Default;

    private readonly VirtualClock _clock = new();

    /// <summary>
    /// A clock that only moves when the code under test moves it. Short timers (the service's poll delays) are "slept
    /// through": the clock jumps by their length and they fire at once. Longer ones (read deadlines) are the fake
    /// clock's own, so they fire only if the game's reads really take that long.
    /// </summary>
    private sealed class VirtualClock : Microsoft.Extensions.Time.Testing.FakeTimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime < TimeSpan.Zero || dueTime > TimeSpan.FromSeconds(1) || period != Timeout.InfiniteTimeSpan)
            {
                return base.CreateTimer(callback, state, dueTime, period);
            }

            Advance(dueTime);
            _ = Task.Run(() => callback(state));
            return new SleptThrough();
        }

        private sealed class SleptThrough : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private static FlowSnapshot S(string date, string state = "CanContinue", int unread = 0, int must = 0, string? next = "2028-07-20", bool live = false)
    {
        return new FlowSnapshot
        {
            Date = DateOnly.Parse(date),
            RawDate = date,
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
    private sealed class FakeFlow(VirtualClock clock, params FlowSnapshot[] timeline) : IGameFlowClient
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
        public List<string?> ExpectDates { get; } = [];
        public List<string?> ExpectStates { get; } = [];

        // Reads answered before the timeline's own: a snapshot, or an exception thrown. Press N queues what ReadsAfterPress says.
        private readonly Queue<object> _queue = new();
        public Dictionary<int, object[]> ReadsAfterPress { get; } = [];

        public void Enqueue(params object[] reads)
        {
            foreach (var read in reads)
            {
                _queue.Enqueue(read);
            }
        }

        public Task<FlowSnapshot> ReadAsync(CancellationToken cancellationToken = default)
        {
            // A read costs what it costs the game: the poll that preceded it and a little more.
            clock.Advance(Real.Poll + TimeSpan.FromMilliseconds(150));

            if (ReadThrows is { } failure)
            {
                throw failure;
            }

            if (_queue.Count > 0)
            {
                return _queue.Dequeue() is FlowSnapshot scripted ? Task.FromResult(Copy(scripted)) : throw new GameUnavailableException("scripted failure");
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

        public Task PressAsync(string? expectDate, string? expectState, CancellationToken cancellationToken = default)
        {
            Presses++;
            ExpectDates.Add(expectDate);
            ExpectStates.Add(expectState);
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

            if (ReadsAfterPress.TryGetValue(Presses, out var reads))
            {
                Enqueue(reads);
            }

            return Task.CompletedTask;
        }

        private static FlowSnapshot Copy(FlowSnapshot s) => new()
        {
            SaveLoaded = s.SaveLoaded,
            Date = s.Date,
            RawDate = s.RawDate,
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

    private ContinueGameService Service(
        FakeFlow flow, IInboxGameClient? inbox = null, IMatchesGameClient? matches = null, Microsoft.Extensions.Logging.ILogger<ContinueGameService>? logger = null,
        ContinueTimings? timings = null, ILineupGameClient? lineup = null)
    {
        if (inbox is null)
        {
            inbox = Substitute.For<IInboxGameClient>();
            inbox.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs(Task.FromResult(new Inbox { Messages = [Message(100)], Total = 1 }));
        }

        if (matches is null)
        {
            matches = Substitute.For<IMatchesGameClient>();
            matches.GetFixturesAsync(default).ReturnsForAnyArgs(Task.FromResult(new TeamFixtures { TeamName = "Real Vilanova" }));
        }

        return new ContinueGameService(flow, inbox, matches, logger, timings ?? Real, _clock, lineup);
    }

    private static async Task<ContinueRun> RunAsync(ContinueGameService service, string? until = null, string? date = null, int? max = null, bool apply = true)
    {
        var result = await service.ContinueAsync(until, date, max, apply);
        Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(e => e.Message)));
        return result.Value;
    }

    // ---- the starting eleven (#199): a warning, never a stop

    private static ILineupGameClient Selected(int? count)
    {
        var client = Substitute.For<ILineupGameClient>();
        client.CountSelectedAsync(Arg.Any<CancellationToken>()).Returns(count);
        return client;
    }

    [Fact]
    public async Task A_dry_run_the_day_before_a_match_warns_of_an_empty_selection_and_still_plans_to_press()
    {
        var flow = new FakeFlow(_clock, S("2028-07-19", next: "2028-07-20"));

        var run = await RunAsync(Service(flow, lineup: Selected(0)), apply: false);

        Assert.Contains("NO starting eleven", Assert.Single(run.Warnings));
        Assert.Contains("set_tactic", run.Warnings[0]);
        Assert.Equal(ContinueStop.None, run.StoppedBecause);
    }

    [Fact]
    public async Task A_run_ending_on_match_day_warns_of_an_incomplete_selection()
    {
        var flow = new FakeFlow(_clock, S("2028-07-19", next: "2028-07-20"), S("2028-07-20", next: "2028-07-20"));

        var run = await RunAsync(Service(flow, lineup: Selected(7)));

        Assert.Equal(ContinueStop.MatchDay, run.StoppedBecause);
        Assert.Contains("only 7 of 11", Assert.Single(run.Warnings));
    }

    [Fact]
    public async Task A_complete_selection_or_a_failed_read_gives_no_warning()
    {
        var flowFull = new FakeFlow(_clock, S("2028-07-19", next: "2028-07-20"));
        var flowUnknown = new FakeFlow(_clock, S("2028-07-19", next: "2028-07-20"));
        var failing = Substitute.For<ILineupGameClient>();
        failing.CountSelectedAsync(Arg.Any<CancellationToken>()).Returns<int?>(_ => throw new GameUnavailableException("down"));

        Assert.Empty((await RunAsync(Service(flowFull, lineup: Selected(11)), apply: false)).Warnings);
        Assert.Empty((await RunAsync(Service(flowUnknown, lineup: Selected(null)), apply: false)).Warnings);
        Assert.Empty((await RunAsync(Service(new FakeFlow(_clock, S("2028-07-19", next: "2028-07-20")), lineup: failing), apply: false)).Warnings);
    }

    [Fact]
    public async Task A_match_days_away_is_not_checked()
    {
        var lineup = Selected(0);
        var run = await RunAsync(Service(new FakeFlow(_clock, S("2028-07-11", next: "2028-07-20")), lineup: lineup), apply: false);

        Assert.Empty(run.Warnings);
        await lineup.DidNotReceive().CountSelectedAsync(Arg.Any<CancellationToken>());
    }

    // ---- the dry run

    [Fact]
    public async Task A_dry_run_presses_nothing_and_says_it_would_press()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12"));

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
        var flow = new FakeFlow(_clock, S("2028-07-11", state));

        var run = await RunAsync(Service(flow), apply: false);

        Assert.Equal(expected, run.StoppedBecause);
        Assert.Equal("No steps", run.Summary);
        Assert.Equal(0, flow.Presses);
    }

    [Fact]
    public async Task A_live_match_is_refused_even_in_CanContinue_at_the_opening_whistle()
    {
        var flow = new FakeFlow(_clock, S("2028-07-14", live: true));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.MatchFlow, run.StoppedBecause);
        Assert.Equal(0, flow.Presses);
    }

    [Fact]
    public async Task Without_a_save_nothing_is_pressed()
    {
        var snapshot = S("2028-07-11");
        snapshot.SaveLoaded = false;
        var flow = new FakeFlow(_clock, snapshot);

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

        var flow = new FakeFlow(_clock, snapshot);

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.Unreadable, run.StoppedBecause);
        Assert.Equal(0, flow.Presses);
    }

    [Fact]
    public async Task A_game_that_cannot_be_reached_before_the_first_click_is_an_error()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11")) { ReadThrows = new GameUnavailableException("closed") };

        var result = await Service(flow).ContinueAsync(null, null, null, true);

        Assert.True(result.HasError<GameUnavailableError>());
        Assert.Equal(0, flow.Presses);
    }

    // ---- stop conditions while advancing

    [Fact]
    public async Task It_stops_at_a_new_message_and_lists_it()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12"), S("2028-07-13", "Messages", unread: 2));
        var inbox = Substitute.For<IInboxGameClient>();
        inbox.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs(
            Task.FromResult(new Inbox { Messages = [Message(100, "Antiga")], Total = 1 }),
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
        var flow = new FakeFlow(_clock, S("2028-07-11", unread: 3), S("2028-07-12", unread: 3), S("2028-07-13", unread: 3));

        var run = await RunAsync(Service(flow), max: 2);

        Assert.Equal(ContinueStop.MaxPresses, run.StoppedBecause);
        Assert.Equal(2, run.Presses);
    }

    [Fact]
    public async Task It_stops_without_pressing_when_a_message_needs_an_answer()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", must: 1), S("2028-07-12"));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.MustRespond, run.StoppedBecause);
        Assert.Equal(0, flow.Presses);
        Assert.Contains("reply_to_message", run.StopDetail);
    }

    [Fact]
    public async Task It_stops_when_a_click_brings_a_message_that_needs_an_answer()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12", "NextUnreadMessage", unread: 1, must: 1));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.MustRespond, run.StoppedBecause);
        Assert.Equal(1, run.Presses);
    }

    [Fact]
    public async Task Until_next_event_presses_from_the_eve_and_stops_on_match_day_without_pressing_there()
    {
        var flow = new FakeFlow(_clock, S("2028-07-17", next: "2028-07-20"), S("2028-07-18", next: "2028-07-20"), S("2028-07-19", next: "2028-07-20"), S("2028-07-20", next: "2028-07-20"), S("2028-07-21", next: "2028-07-27"));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.MatchDay, run.StoppedBecause);
        Assert.Equal(3, flow.Presses);
        Assert.Equal(new DateOnly(2028, 7, 20), run.After.Date);
    }

    [Fact]
    public async Task Until_next_match_stops_on_match_day_too()
    {
        var flow = new FakeFlow(_clock, S("2028-07-18"), S("2028-07-19"), S("2028-07-20"), S("2028-07-21"));

        var run = await RunAsync(Service(flow), "next_match");

        Assert.Equal(ContinueStop.MatchDay, run.StoppedBecause);
        Assert.Equal(2, flow.Presses);
    }

    [Fact]
    public async Task Until_next_match_goes_past_new_messages_but_not_past_one_that_needs_an_answer()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12", unread: 2), S("2028-07-13", unread: 3), S("2028-07-14", unread: 3, must: 1), S("2028-07-15"));

        var run = await RunAsync(Service(flow), "next_match");

        Assert.Equal(ContinueStop.MustRespond, run.StoppedBecause);
        Assert.Equal(3, flow.Presses);
    }

    [Fact]
    public async Task Next_step_presses_once_even_from_the_eve_and_then_match_day_is_refused()
    {
        var flow = new FakeFlow(_clock, S("2028-07-19"), S("2028-07-20"), S("2028-07-21"));
        var service = Service(flow);

        var dry = await RunAsync(service, "next_step", apply: false);
        Assert.Contains(dry.Notes, note => note.Contains("leads to match day"));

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
            var flow = new FakeFlow(_clock, S("2028-07-20"), S("2028-07-21"));

            var run = await RunAsync(Service(flow), until, until == "date" ? "2028-07-25" : null);

            Assert.Equal(ContinueStop.MatchDay, run.StoppedBecause);
            Assert.Equal(0, flow.Presses);
        }
    }

    [Fact]
    public async Task Until_date_stops_at_the_date_and_may_pass_the_eve()
    {
        var flow = new FakeFlow(_clock, S("2028-07-18"), S("2028-07-19"), S("2028-07-20"));

        var run = await RunAsync(Service(flow), "date", "2028-07-20");

        // The eve doesn't stop a dated run; match day does, and the date was reached there too.
        Assert.Equal(2, flow.Presses);
        Assert.Equal(new DateOnly(2028, 7, 20), run.After.Date);
        Assert.True(run.StoppedBecause is ContinueStop.TargetDate or ContinueStop.MatchDay);
    }

    [Fact]
    public async Task Until_date_stops_at_the_target_when_no_match_is_near()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", next: null), S("2028-07-12", next: null), S("2028-07-13", next: null), S("2028-07-14", next: null));

        var run = await RunAsync(Service(flow), "date", "2028-07-13");

        Assert.Equal(ContinueStop.TargetDate, run.StoppedBecause);
        Assert.Equal(2, flow.Presses);
    }

    [Fact]
    public async Task It_stops_at_the_cap_on_clicks()
    {
        var flow = new FakeFlow(_clock, S("2028-07-01", next: null), S("2028-07-02", next: null), S("2028-07-03", next: null), S("2028-07-04", next: null));

        var run = await RunAsync(Service(flow), max: 3);

        Assert.Equal(ContinueStop.MaxPresses, run.StoppedBecause);
        Assert.Equal(3, flow.Presses);
        Assert.Equal("3 Done", run.Summary);
    }

    [Fact]
    public async Task It_stops_when_the_flow_lands_in_a_state_it_does_not_know()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12", "Training"));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.UnknownState, run.StoppedBecause);
        Assert.Equal(1, flow.Presses);
    }

    [Fact]
    public async Task It_walks_the_continue_flow_screens_it_knows()
    {
        var flow = new FakeFlow(_clock,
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
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12"), S("2028-07-13")) { ProcessingReads = 5 };

        var run = await RunAsync(Service(flow), max: 2);

        Assert.Equal(2, flow.Presses);
        Assert.Equal(ContinueStop.MaxPresses, run.StoppedBecause);
        Assert.Equal(new DateOnly(2028, 7, 13), run.After.Date);
    }

    [Fact]
    public async Task A_click_that_shows_no_effect_is_not_repeated()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12")) { IgnoresClicks = true };

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.NoEffect, run.StoppedBecause);
        Assert.Equal(1, flow.Presses);
        Assert.Equal("1 Unknown", run.Summary);
    }

    [Theory]
    [InlineData("Fixtures")]
    [InlineData("Results")]
    public async Task A_silent_click_in_a_navigation_state_opens_the_screen_and_one_more_click_follows(string state)
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", state), S("2028-07-11", state), S("2028-07-11", "CanContinue"));

        var run = await RunAsync(Service(flow), until: "next_event", max: 2);

        Assert.Equal(2, flow.Presses);
        Assert.Equal(2, run.Presses);
        Assert.Equal(["2028-07-11", "2028-07-11"], flow.ExpectDates);
        Assert.Equal([state, state], flow.ExpectStates);
        Assert.Equal("CanContinue", run.After.State);
        Assert.Equal(1, run.Settled);
        Assert.Equal(0, run.NotConfirmed);
        Assert.Equal(ContinueStop.MaxPresses, run.StoppedBecause);
    }

    [Theory]
    [InlineData("Fixtures")]
    [InlineData("Results")]
    public async Task Two_silent_clicks_in_a_navigation_state_stop_as_no_effect(string state)
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", state), S("2028-07-12", "CanContinue")) { IgnoresClicks = true };

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.NoEffect, run.StoppedBecause);
        Assert.Equal(2, flow.Presses);
        Assert.Equal(2, run.Presses);
        // Both clicks are in doubt: the navigation click (screen unconfirmed) and the second one (no effect).
        Assert.Equal(2, run.NotConfirmed);
    }

    [Fact]
    public async Task The_navigation_click_counts_in_the_cap()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", "Fixtures"), S("2028-07-11", "Fixtures"), S("2028-07-11", "CanContinue"));

        var run = await RunAsync(Service(flow), max: 1);

        Assert.Equal(1, flow.Presses);
        Assert.Equal(ContinueStop.MaxPresses, run.StoppedBecause);
        // The one click sent is counted, not left out of the outcome counts.
        Assert.Equal(1, run.NotConfirmed);
        Assert.Equal("1 Unknown", run.Summary);
    }

    [Fact]
    public async Task A_silent_click_in_can_continue_stops_at_once_as_no_effect()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12")) { IgnoresClicks = true };

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.NoEffect, run.StoppedBecause);
        Assert.Equal(1, flow.Presses);
    }

    [Fact]
    public async Task A_game_that_keeps_processing_is_waited_for_with_a_deadline_and_not_clicked_again()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12")) { ProcessesForever = true };

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.ProcessingTimeout, run.StoppedBecause);
        Assert.Equal(1, flow.Presses);
        Assert.Equal("1 Unknown", run.Summary);
    }

    [Fact]
    public async Task A_game_that_only_fails_to_answer_after_a_click_is_not_proof_the_click_worked()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12"));
        flow.OnPress = () => flow.ReadThrows = new GameUnavailableException("busy");

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.Unreadable, run.StoppedBecause);
        Assert.Equal(1, flow.Presses);
        Assert.Equal("1 Unknown", run.Summary);
    }

    [Fact]
    public void A_read_with_missing_values_is_not_a_change()
    {
        var blank = new FlowSnapshot { State = null, Date = null, Unread = null, MustRespond = null };

        Assert.False(ContinueRules.Changed(S("2028-07-11"), blank));
        Assert.True(ContinueRules.Changed(S("2028-07-11"), S("2028-07-11", "Messages")));
        Assert.True(ContinueRules.Changed(S("2028-07-11"), S("2028-07-11", "Processing")));
    }

    [Fact]
    public async Task Failures_before_the_game_answers_are_waited_through()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12"));
        flow.ReadsAfterPress[1] = [new GameUnavailableException("x"), new GameUnavailableException("x"), S("2028-07-12")];

        var run = await RunAsync(Service(flow), max: 1);

        Assert.Equal(1, flow.Presses);
        Assert.Equal("1 Done", run.Summary);
        Assert.Equal(new DateOnly(2028, 7, 12), run.After.Date);
    }

    // ---- settling: two equal idle reads, never one passing screen

    [Fact]
    public async Task A_screen_the_flow_passes_through_is_not_taken_as_settled()
    {
        // CanContinue -> Processing -> Messages -> Processing -> the day done: one idle read in the middle must not settle it.
        var processing = S("2028-07-11", "Processing");
        processing.Processing = true;
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12", next: null));
        flow.ReadsAfterPress[1] = [processing, S("2028-07-11", "Messages"), processing, processing];

        var run = await RunAsync(Service(flow), max: 1);

        Assert.Equal("CanContinue", run.After.State);
        Assert.Equal(new DateOnly(2028, 7, 12), run.After.Date);
        Assert.Equal("1 Done", run.Summary);
    }

    [Fact]
    public async Task A_late_read_equal_to_the_one_before_the_click_is_not_no_effect_while_the_grace_lasts()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12"));
        flow.ReadsAfterPress[1] = [S("2028-07-11"), S("2028-07-11"), S("2028-07-11"), S("2028-07-12")];

        var run = await RunAsync(Service(flow), max: 1);

        Assert.Equal(new DateOnly(2028, 7, 12), run.After.Date);
        Assert.Equal("1 Done", run.Summary);
        Assert.Equal(1, flow.Presses);
    }

    [Fact]
    public async Task Processing_with_an_unknown_live_match_for_seconds_is_waited_through_not_settled()
    {
        var processing = S("2028-07-11", "Processing");
        processing.Processing = true;
        processing.LiveMatch = null;
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12"));
        flow.ReadsAfterPress[1] = Enumerable.Repeat<object>(processing, 4).ToArray();

        var begun = _clock.GetUtcNow();

        var run = await RunAsync(Service(flow), max: 1);

        // Over 3.2 s of Processing with the live match unknown: waited through, one click, no second one.
        Assert.True(_clock.GetUtcNow() - begun >= TimeSpan.FromSeconds(3.2));
        Assert.Equal(1, flow.Presses);
        Assert.Equal(new DateOnly(2028, 7, 12), run.After.Date);
        Assert.Equal(ContinueStop.MaxPresses, run.StoppedBecause);
    }

    [Fact]
    public async Task It_does_not_press_when_too_little_of_the_budget_is_left_to_see_the_click_through()
    {
        var days = Enumerable.Range(0, 40).Select(day => S(new DateOnly(2028, 8, 1).AddDays(day).ToString("yyyy-MM-dd"), next: null)).ToArray();
        var flow = new FakeFlow(_clock, days);
        var timings = Real with { Budget = TimeSpan.FromSeconds(25) };

        var run = await RunAsync(Service(flow, timings: timings), max: 40);

        Assert.Equal(ContinueStop.TimeBudget, run.StoppedBecause);
        Assert.InRange(flow.Presses, 2, 8);
        // Every click sent was seen through: the run ended between clicks, not with one in doubt.
        Assert.Equal(flow.Presses, run.Settled);
        Assert.Equal(0, run.NotConfirmed);
    }

    [Fact]
    public async Task A_read_of_the_inbox_after_the_run_gives_up_at_its_deadline()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", next: null), S("2028-07-12", next: null));
        var inbox = Substitute.For<IInboxGameClient>();
        var calls = 0;
        inbox.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs(call =>
        {
            // The baseline read answers; the later ones hang until their own deadline cancels them.
            if (++calls == 1)
            {
                return Task.FromResult(new Inbox { Messages = [Message(100)], Total = 1 });
            }

            var token = call.ArgAt<CancellationToken>(4);
            return Task.Run<Inbox>(async () =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return new Inbox();
            });
        });
        var run = default(ContinueRun);

        var pending = Task.Run(async () => run = await RunAsync(Service(flow, inbox), max: 1));

        // The deadline is virtual: it only fires when the clock passes it.
        while (!pending.IsCompleted)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(1);
        }

        await pending;
        Assert.Equal(ContinueStop.MaxPresses, run!.StoppedBecause);
        Assert.Contains(run.Notes, note => note.Contains("couldn't be read"));
    }

    [Fact]
    public async Task The_click_carries_the_date_of_the_snapshot_it_was_decided_on()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", next: null), S("2028-07-12", next: null), S("2028-07-13", next: null));

        await RunAsync(Service(flow), max: 2);

        Assert.Equal(["2028-07-11", "2028-07-12"], flow.ExpectDates);
        Assert.Equal(["CanContinue", "CanContinue"], flow.ExpectStates);
    }

    [Fact]
    public async Task A_refusal_by_the_plugins_own_rule_is_a_stop_with_its_text_and_is_not_repeated()
    {
        const string text = "Continue refused: the state 'Tactics' is a step before the match; nothing was pressed.";
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12")) { PressThrows = new GameRejectedException(text) };

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.PluginRefused, run.StoppedBecause);
        Assert.Equal(text, run.StopDetail);
        Assert.Equal("1 Failed", run.Summary);
        Assert.Equal(1, flow.Presses);
    }

    [Fact]
    public async Task Another_refusal_stays_a_plain_refusal()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12")) { PressThrows = new GameRejectedException("A match is being played.") };

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.Refused, run.StoppedBecause);
    }

    [Fact]
    public async Task The_click_sends_the_dates_exactly_as_the_plugin_wrote_it()
    {
        var first = S("2028-07-11", next: null);
        first.RawDate = "raw-11";
        var second = S("2028-07-12", next: null);
        second.RawDate = "raw-12";
        var flow = new FakeFlow(_clock, first, second, S("2028-07-13", next: null));

        await RunAsync(Service(flow), max: 2);

        Assert.Equal(["raw-11", "raw-12"], flow.ExpectDates);

    }

    [Fact]
    public async Task The_game_is_read_again_right_before_the_first_click()
    {
        // Idle when the plan was made, on a pre-match screen by the time of the click: nothing is pressed.
        var flow = new FakeFlow(_clock, S("2028-07-14", "Tactics", next: "2028-07-14"));
        flow.Enqueue(S("2028-07-13", "CanContinue", next: "2028-07-20"));

        var result = await Service(flow).ContinueAsync(null, null, null, true);

        Assert.Equal(ContinueStop.MatchDay, result.Value.StoppedBecause);
        Assert.Equal(0, flow.Presses);
        Assert.Equal("Tactics", result.Value.Before.State);
    }

    [Fact]
    public async Task An_apply_refuses_a_game_that_is_busy_when_it_begins()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", "Processing"));

        var result = await Service(flow).ContinueAsync(null, null, null, true);

        Assert.True(result.HasError<PlanChangedError>());
        Assert.Equal(0, flow.Presses);
    }

    // ---- unread messages: the base follows the lowest seen

    [Fact]
    public async Task Unread_that_falls_and_then_rises_is_news()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", unread: 5), S("2028-07-12", unread: 0), S("2028-07-13", unread: 3), S("2028-07-14", unread: 3));

        var run = await RunAsync(Service(flow));

        Assert.Equal(ContinueStop.NewMessage, run.StoppedBecause);
        Assert.Equal(2, flow.Presses);
    }

    [Fact]
    public async Task A_message_with_a_newer_id_is_news_even_when_the_unread_count_did_not_move()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", unread: 1), S("2028-07-12", unread: 1), S("2028-07-13", unread: 1));
        var inbox = Substitute.For<IInboxGameClient>();
        inbox.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs(
            Task.FromResult(new Inbox { Messages = [Message(100)], Total = 1 }),
            Task.FromResult(new Inbox { Messages = [Message(105), Message(100)], Total = 2 }));

        var run = await RunAsync(Service(flow, inbox));

        Assert.Equal(ContinueStop.NewMessage, run.StoppedBecause);
        Assert.Equal(1, flow.Presses);
        Assert.Equal([105], run.NewMessages.Select(m => m.Id));
    }

    [Fact]
    public async Task The_newest_message_is_the_highest_id_of_a_page_not_the_first_row()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", next: null), S("2028-07-12", next: null));
        var inbox = Substitute.For<IInboxGameClient>();
        inbox.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs(
            Task.FromResult(new Inbox { Messages = [Message(100), Message(105), Message(103)], Total = 3 }));

        var run = await RunAsync(Service(flow, inbox), max: 1);

        Assert.Equal(105, run.NewestMessageBefore);
        Assert.Empty(run.NewMessages);
    }

    [Fact]
    public async Task An_inbox_with_messages_but_no_rows_leaves_the_newest_unknown()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", next: null), S("2028-07-12", next: null));
        var inbox = Substitute.For<IInboxGameClient>();
        inbox.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs(Task.FromResult(new Inbox { Messages = [], Total = 7 }));

        var run = await RunAsync(Service(flow, inbox), max: 1);

        Assert.Null(run.NewestMessageBefore);
        Assert.Contains(run.Notes, note => note.Contains("listed none"));
    }

    [Fact]
    public async Task A_refused_click_fails_the_step_and_stops()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12")) { PressThrows = new GameRejectedException("A match is being played.") };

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
        var flow = new FakeFlow(_clock, S("2028-07-01", next: null), S("2028-07-02", next: null), S("2028-07-03", next: null)) { OnPress = cts.Cancel };

        var result = await Service(flow).ContinueAsync(null, null, 5, true, cts.Token);

        Assert.Equal(ContinueStop.Cancelled, result.Value.StoppedBecause);
        Assert.Equal(1, flow.Presses);
        Assert.Equal("1 Done", result.Value.Summary);
    }

    // ---- a plan token's step, validation, results

    [Fact]
    public async Task An_apply_whose_flow_changed_since_the_dry_run_presses_nothing()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12"));
        var service = Service(flow);

        var dry = await RunAsync(service, apply: false);
        var result = await service.ContinueAsync(null, null, null, true, planMatches: key => key == dry.StepKey + "x");

        Assert.True(result.HasError<PlanChangedError>());
        Assert.Equal(0, flow.Presses);

        var accepted = await service.ContinueAsync(null, null, null, true, planMatches: key => key == dry.StepKey);
        Assert.True(accepted.IsSuccess);
        Assert.True(flow.Presses > 0);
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
        var flow = new FakeFlow(_clock, S("2028-07-11"), S("2028-07-12"));

        var result = await Service(flow).ContinueAsync(until, date, max, true);

        Assert.Contains(result.Errors.OfType<ValidationError>(), error => error.PropertyName == field);
        Assert.Equal(0, flow.Presses);
    }

    [Fact]
    public async Task Results_played_in_the_days_advanced_are_listed()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", next: null), S("2028-07-13", next: null));
        var matches = Substitute.For<IMatchesGameClient>();
        matches.GetFixturesAsync(default).ReturnsForAnyArgs(Task.FromResult(new TeamFixtures
        {
            TeamName = "Real Vilanova",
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
        Home = new MatchSide { TeamId = 1, TeamName = "Real Vilanova", Goals = 2 },
        Away = new MatchSide { TeamId = 2, TeamName = "Rival", Goals = 1 }
    };

    [Fact]
    public async Task What_could_not_be_read_afterwards_becomes_a_note_not_a_failure()
    {
        var flow = new FakeFlow(_clock, S("2028-07-11", next: null), S("2028-07-12", next: null));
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
