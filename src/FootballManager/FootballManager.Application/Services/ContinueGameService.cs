using System.Globalization;
using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Flow;
using FootballManager.Domain.Matches;
using FootballManager.Domain.Messages;
using Microsoft.Extensions.Logging;

namespace FootballManager.Application.Services;

public interface IContinueGameService
{
    /// <summary>
    /// Presses Continue until something needs the user's attention (see <see cref="ContinueRules"/>), up to a cap of
    /// clicks, waiting for the game to settle after each, and reports where and why it stopped. A dry run presses
    /// nothing: it says what would happen first and why it would not press at all, if it wouldn't.
    /// </summary>
    /// <param name="until">"next_step", "next_event" (the default), "next_match" or "date".</param>
    /// <param name="date">For until=date: the day (yyyy-MM-dd) to go up to, at most <see cref="ContinueGameService.MaxDays"/> days ahead.</param>
    /// <param name="maxPresses">The cap on clicks, 1 to <see cref="ContinueGameService.MaxPressesLimit"/>; 30 by default.</param>
    /// <param name="planMatches">
    /// With a plan token: tells whether the request and the game's flow now are what the dry run showed; when not,
    /// nothing is pressed and the result fails with <see cref="PlanChangedError"/>.
    /// </param>
    Task<Result<ContinueRun>> ContinueAsync(
        string? until, string? date, int? maxPresses, bool apply, CancellationToken cancellationToken = default,
        Func<string, bool>? planMatches = null);
}

/// <summary>How long continue_game waits at each point; the defaults are for the game, tests give short ones.</summary>
/// <param name="Poll">Between two reads while settling.</param>
/// <param name="NoEffectGrace">How long a click may show nothing before the run stops (and doesn't press again).</param>
/// <param name="ProcessingTimeout">How long the game may keep working after a click (also capped by what is left of the budget).</param>
/// <param name="Budget">The whole run.</param>
/// <param name="StableGap">Two equal idle reads at least this far apart make the game "settled" (one idle read may be a passing screen).</param>
/// <param name="ReadTimeout">Each read of the game's flow gives up after this.</param>
public sealed record ContinueTimings(
    TimeSpan Poll, TimeSpan NoEffectGrace, TimeSpan ProcessingTimeout, TimeSpan Budget, TimeSpan? StableGap = null, TimeSpan? ReadTimeout = null)
{
    // Seen live: Processing reads took up to 3.4 s each, a day's processing a few seconds, an autosave longer.
    public static readonly ContinueTimings Default = new(
        TimeSpan.FromMilliseconds(400), TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(90), TimeSpan.FromMinutes(5),
        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10));

    public TimeSpan Gap => StableGap ?? TimeSpan.FromSeconds(1);
    public TimeSpan Read => ReadTimeout ?? TimeSpan.FromSeconds(10);
}

// The loop (press, wait for the game to settle, read, decide) lives here, away from the HTTP, so each stop condition
// is tested with a fake game. The one rule that matters most: Continue is never pressed twice without having seen the
// first click take effect, so a game that is slow to show it is waited for, not clicked again.
public class ContinueGameService(
    IGameFlowClient flow,
    IInboxGameClient inbox,
    IMatchesGameClient matches,
    ILogger<ContinueGameService>? logger = null,
    ContinueTimings? timings = null,
    TimeProvider? time = null,
    ILineupGameClient? lineup = null) : IContinueGameService
{
    public const int DefaultMaxPresses = 30;
    public const int MaxPressesLimit = 100;
    public const int MaxDays = 60;
    private const int NewMessagesRead = 20;
    private const int NewestPage = 10;

    /// <summary>How the plugin's own Continue rule words a refusal.</summary>
    public const string ContinueRefusedPrefix = "Continue refused:";

    private readonly ContinueTimings _timings = timings ?? ContinueTimings.Default;
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    // The run's own clock, on the injected time (tests give a virtual one): what is left of the budget caps every wait.
    private sealed class RunClock(TimeProvider time, TimeSpan budget)
    {
        private readonly long _start = time.GetTimestamp();

        public TimeSpan Elapsed => time.GetElapsedTime(_start);
        public TimeSpan Remaining => budget - Elapsed;
    }

    // A token that gives up after the shorter of the read deadline and what is left of the budget (never below a short
    // floor, so the reads that report what happened still get a chance after the budget is spent).
    private CancellationTokenSource Bounded(CancellationToken outer, RunClock clock)
    {
        var limit = TimeSpan.FromSeconds(2);
        var left = clock.Remaining > limit ? clock.Remaining : limit;
        var timeout = new CancellationTokenSource(_timings.Read < left ? _timings.Read : left, _time);

        return CancellationTokenSource.CreateLinkedTokenSource(outer, timeout.Token);
    }

    public async Task<Result<ContinueRun>> ContinueAsync(
        string? until, string? date, int? maxPresses, bool apply, CancellationToken cancellationToken = default,
        Func<string, bool>? planMatches = null)
    {
        var clock = new RunClock(_time, _timings.Budget);
        var errors = new List<ValidationError>();
        var mode = ParseUntil(until, errors);
        var cap = maxPresses ?? DefaultMaxPresses;
        DateOnly? target = null;

        if (cap is < 1 or > MaxPressesLimit)
        {
            errors.Add(new ValidationError(nameof(maxPresses), [$"maxPresses runs 1 to {MaxPressesLimit}."]));
        }

        if (mode == ContinueUntil.Date)
        {
            if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                errors.Add(new ValidationError(nameof(date), ["until=date needs a date as yyyy-MM-dd."]));
            }
            else
            {
                target = parsed;
            }
        }
        else if (!string.IsNullOrWhiteSpace(date))
        {
            errors.Add(new ValidationError(nameof(date), ["date only goes with until=date."]));
        }

        if (errors.Count > 0)
        {
            return Result.Fail<ContinueRun>(errors);
        }

        if (mode == ContinueUntil.NextStep)
        {
            cap = 1;
        }

        var before = await TryReadAsync(cancellationToken, clock);

        if (before is null)
        {
            return Result.Fail<ContinueRun>(new GameUnavailableError("Football Manager didn't answer: is the game running with the MCPFM plugin, and not busy processing?"));
        }

        if (target is { } day && before.Date is { } today && day.DayNumber - today.DayNumber > MaxDays)
        {
            return Result.Fail<ContinueRun>(new ValidationError(nameof(date),
                [$"The date is more than {MaxDays} days after the game's date ({today:yyyy-MM-dd}): advance in smaller steps."]));
        }

        var run = new ContinueRun
        {
            Applied = apply,
            Until = mode,
            TargetDate = target,
            MaxPresses = cap,
            Before = before,
            After = before,
            StepKey = ContinueRules.KeyOf(before, mode, target, cap)
        };

        var first = ContinueRules.Decide(before, mode, target, cap, 0, before.Unread ?? 0);

        if (!apply)
        {
            run.StoppedBecause = first.Action == ContinueAction.Press ? ContinueStop.None : first.Reason;
            run.StopDetail = first.Action == ContinueAction.Press ? WouldStopAt(mode, target, cap) : first.Detail;

            if (first.Action == ContinueAction.Press && mode == ContinueUntil.NextStep
                && before is { NoFixture: false, NextMatchDate: { } fixtureDay, Date: { } today2 } && fixtureDay.DayNumber - today2.DayNumber == 1)
            {
                run.Notes.Add($"The next match is tomorrow ({fixtureDay:yyyy-MM-dd}): this click leads to match day. The tool will stop there without pressing again; the match is played in the game.");
            }

            if (first.Action == ContinueAction.Wait)
            {
                run.Notes.Add("The game is busy now: ask again when it is idle (state CanContinue).");
            }

            await AddLineupWarningAsync(run, before, cancellationToken);

            return Result.Ok(run);
        }

        // The newest message first, then the game again: the first read is old by now (the plan check, the inbox read), and
        // a click must be decided on what the game says right before it.
        run.NewestMessageBefore = await NewestMessageIdAsync(run, clock);
        var fresh = await TryReadAsync(cancellationToken, clock);

        if (fresh is null)
        {
            return Result.Fail<ContinueRun>(new GameUnavailableError("The game didn't answer when about to press Continue. Nothing was pressed."));
        }

        run.Before = fresh;
        run.After = fresh;
        run.StepKey = ContinueRules.KeyOf(fresh, mode, target, cap);

        if (ContinueRules.Decide(fresh, mode, target, cap, 0, fresh.Unread ?? 0).Action == ContinueAction.Wait)
        {
            return Result.Fail<ContinueRun>(new PlanChangedError(
                $"The game is busy (state {fresh.State}). Nothing was pressed: ask again when it is idle, with a new dry run."));
        }

        if (planMatches is not null && !planMatches(run.StepKey))
        {
            return Result.Fail<ContinueRun>(new PlanChangedError(
                "The game's flow (its date, Continue state, messages or next match) or the request changed since the dry run. " +
                "Nothing was pressed: run the dry run again and show the user the new plan."));
        }

        await RunAsync(run, mode, target, cap, clock, cancellationToken);

        // The run ended right after a navigation click that no later click confirmed (the cap, a stop, a refusal): that click
        // is in doubt, so it is counted as unknown instead of vanishing from the outcome counts.
        if (run.NavigationUnconfirmed)
        {
            run.NotConfirmed++;
        }

        await AddWhatHappenedAsync(run, clock);
        await AddLineupWarningAsync(run, run.After, cancellationToken);

        if (cancellationToken.IsCancellationRequested && run.Presses > 0)
        {
            CancelledWrites.Log(logger, "continue_game", run.Summary,
                [$"{run.Presses} click(s), game now at {run.After.Date:yyyy-MM-dd} in state {run.After.State}"], run.Notes);
        }

        return Result.Ok(run);
    }

    private async Task RunAsync(ContinueRun run, ContinueUntil mode, DateOnly? target, int cap, RunClock clock, CancellationToken cancellationToken)
    {
        var baseline = run.Before.Unread ?? 0;
        var newMessageSeen = false;
        var snapshot = run.Before;
        var openedScreen = false;

        while (true)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                Stop(run, ContinueStop.Cancelled, "The client cancelled the request: no more clicks were made.");
                return;
            }

            // Only fewer unread than before moves the base down (messages read in the game): news is what comes above the lowest.
            baseline = Math.Min(baseline, snapshot.Unread ?? baseline);

            var verdict = ContinueRules.Decide(snapshot, mode, target, cap, run.Presses, baseline, newMessageSeen);

            if (verdict.Action == ContinueAction.Stop)
            {
                Stop(run, verdict.Reason, verdict.Detail);
                return;
            }

            // A click needs time to show (the grace) and to settle (two reads a gap apart): without it the run would end
            // with a click in doubt, so it stops before pressing.
            if (clock.Remaining < _timings.NoEffectGrace + _timings.Gap)
            {
                Stop(run, ContinueStop.TimeBudget,
                    $"Less than {(_timings.NoEffectGrace + _timings.Gap).TotalSeconds:0} s of the {_timings.Budget.TotalSeconds:0} s budget is left, too little to see a click through: nothing more was pressed.");
                return;
            }

            if (verdict.Action == ContinueAction.Wait)
            {
                // A settled snapshot is never busy and the first one was refused when busy: defensive, never press.
                Stop(run, ContinueStop.Busy, verdict.Detail);
                return;
            }

            // The click. Not cancellable once decided: half a click doesn't exist, and the loop checks the token above.
            run.Presses++;

            try
            {
                await flow.PressAsync(snapshot.RawDate ?? snapshot.Date?.ToString("yyyy-MM-dd"), snapshot.State, CancellationToken.None);
            }
            catch (GameRejectedException exception) when (exception.Message.StartsWith(ContinueRefusedPrefix, StringComparison.Ordinal))
            {
                // The plugin's own Continue rule said no: nothing was pressed, and it is not asked again.
                run.Refused++;
                run.Notes.Add($"The plugin refused click {run.Presses}.");
                Stop(run, ContinueStop.PluginRefused, exception.Message);
                return;
            }
            catch (Exception exception) when (exception is GameRejectedException or GameIncompatibleException)
            {
                run.Refused++;
                run.Notes.Add($"The game or plugin refused click {run.Presses}: {exception.Message}");
                Stop(run, ContinueStop.Refused, "The click was refused; nothing was pressed after it.");
                return;
            }
            catch (GameUnavailableException exception)
            {
                run.NotConfirmed++;
                run.Notes.Add($"Click {run.Presses} may have been sent, but the game stopped answering ({exception.Message}). Check the game before pressing again.");
                Stop(run, ContinueStop.Unreadable, "The game stopped answering after a click: nothing more was pressed.");
                return;
            }

            var left = clock.Remaining;
            var after = await SettleAsync(snapshot, left < _timings.ProcessingTimeout ? left : _timings.ProcessingTimeout, clock);
            run.After = after.Snapshot;

            switch (after.Outcome)
            {
                case SettleOutcome.NoEffect when ContinueRules.MayOpenScreen(snapshot.State, openedScreen)
                                                  && after.Snapshot.State == snapshot.State && after.Snapshot.Date == snapshot.Date:
                    // Navigation click (Fixtures/Results): the screen of the day opened and nothing else moved. One more click,
                    // decided again by the rules on what the game says (same state and date, so the plugin's guard still holds),
                    // counted in presses and the cap; a second silent click stops as NoEffect below.
                    openedScreen = true;
                    run.NavigationUnconfirmed = true;
                    run.Notes.Add($"Click {run.Presses} only opened the screen of the day (state {snapshot.State}, no change in state, date or messages): one more click may follow.");
                    snapshot = after.Snapshot;
                    break;
                case SettleOutcome.NoEffect:
                    run.NotConfirmed++;
                    run.Notes.Add($"Click {run.Presses} showed no effect (state, date and messages unchanged) in {_timings.NoEffectGrace.TotalSeconds:0} s: it may take effect later. Check the game before pressing again.");
                    Stop(run, ContinueStop.NoEffect, "A click showed no effect: nothing more was pressed.");
                    return;
                case SettleOutcome.Unanswered:
                    run.NotConfirmed++;
                    run.Notes.Add($"Click {run.Presses} was sent, but the game didn't answer a single read for {_timings.NoEffectGrace.TotalSeconds:0} s, so nothing shows whether it took effect. Check the game before pressing again.");
                    Stop(run, ContinueStop.Unreadable, "The game didn't answer after a click: nothing more was pressed.");
                    return;
                case SettleOutcome.Timeout:
                    run.NotConfirmed++;
                    run.Notes.Add($"Click {run.Presses} took effect, but the game was still working (state {after.Snapshot.State}) at the deadline.");
                    Stop(run, ContinueStop.ProcessingTimeout, "The game kept processing: nothing more was pressed. Ask again when it is idle.");
                    return;
                default:
                    run.Settled++;
                    openedScreen = false;
                    run.NavigationUnconfirmed = false;
                    snapshot = after.Snapshot;
                    break;
            }

            // A message can arrive while the unread count stays (one read, one came): the newest id says.
            if (run.NewestMessageBefore is { } newestBefore && await NewestMessageIdAsync(run, clock, quiet: true) is { } newestNow && newestNow > newestBefore)
            {
                newMessageSeen = true;
            }
        }
    }

    private static void Stop(ContinueRun run, ContinueStop reason, string? detail)
    {
        run.StoppedBecause = reason;
        run.StopDetail = detail;
    }

    private enum SettleOutcome
    {
        Settled,
        NoEffect,
        Unanswered,
        Timeout
    }

    private readonly record struct Settled(SettleOutcome Outcome, FlowSnapshot Snapshot);

    // One read of the game's flow with its own short deadline; null when it didn't answer (failed or too slow).
    private async Task<FlowSnapshot?> TryReadAsync(CancellationToken cancellationToken, RunClock clock)
    {
        using var timeout = Bounded(cancellationToken, clock);

        try
        {
            return await flow.ReadAsync(timeout.Token);
        }
        catch (Exception exception) when (exception is GameUnavailableException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    // Waits for the game after a click, for at most <deadline>: first for the click to show (a difference between two
    // values the game answered, or a busy read), then for the game to be idle and complete in two reads in a row, a gap
    // apart (one idle read can be a screen the flow passes through, as CanContinue -> Processing -> Messages -> Processing).
    // A read that fails is no evidence of anything: with only failures until the grace ends, the run stops as unanswered.
    private async Task<Settled> SettleAsync(FlowSnapshot pre, TimeSpan deadline, RunClock runClock)
    {
        var begun = _time.GetTimestamp();
        var seenChange = false;
        var answered = false;
        var last = pre;
        FlowSnapshot? candidate = null;
        var candidateAt = TimeSpan.Zero;

        while (true)
        {
            await Task.Delay(_timings.Poll, _time);

            var now = await TryReadAsync(CancellationToken.None, runClock);
            var elapsed = _time.GetElapsedTime(begun);

            if (now is not null)
            {
                answered = true;
                last = now;

                if (ContinueRules.Changed(pre, now))
                {
                    seenChange = true;
                }

                if (seenChange && !ContinueRules.IsBusy(now) && (now.IsComplete || ContinueRules.StopsWithoutDetail(now)))
                {
                    if (candidate is not null && ContinueRules.Same(candidate, now))
                    {
                        if (elapsed - candidateAt >= _timings.Gap)
                        {
                            return new Settled(SettleOutcome.Settled, now);
                        }
                    }
                    else
                    {
                        candidate = now;
                        candidateAt = elapsed;
                    }
                }
                else
                {
                    candidate = null;
                }
            }
            else
            {
                candidate = null;
            }

            if (!seenChange && elapsed >= _timings.NoEffectGrace)
            {
                return new Settled(answered ? SettleOutcome.NoEffect : SettleOutcome.Unanswered, last);
            }

            if (elapsed >= deadline)
            {
                return new Settled(seenChange ? SettleOutcome.Timeout : answered ? SettleOutcome.NoEffect : SettleOutcome.Unanswered, last);
            }
        }
    }

    private static string WouldStopAt(ContinueUntil mode, DateOnly? target, int cap)
    {
        return mode switch
        {
            ContinueUntil.NextStep => "It would press once and report.",
            ContinueUntil.Date => $"It would press up to {cap} time(s) until {target:yyyy-MM-dd}, stopping earlier at a new message, a message needing an answer, an unknown state or the user's match day (it never presses on it).",
            ContinueUntil.NextMatch => $"It would press up to {cap} time(s) until the user's match day, stopping earlier only at a message needing an answer or an unknown state (new messages don't stop it); on match day it stops without pressing.",
            _ => $"It would press up to {cap} time(s), stopping at the first new message, message needing an answer or unknown state, or on the user's match day (it never presses on it)."
        };
    }

    private static ContinueUntil ParseUntil(string? until, List<ValidationError> errors)
    {
        switch ((until ?? "next_event").Trim().ToLowerInvariant())
        {
            case "next_event":
                return ContinueUntil.NextEvent;
            case "next_step":
                return ContinueUntil.NextStep;
            case "next_match":
                return ContinueUntil.NextMatch;
            case "date":
                return ContinueUntil.Date;
            default:
                errors.Add(new ValidationError(nameof(until), ["until is one of next_step, next_event (the default), next_match or date."]));
                return ContinueUntil.NextEvent;
        }
    }

    // ---- what happened: messages and results of the days gone by (best effort: the game may still be busy)

    // The newest message id, from a page of the newest few (not only the first row: the order is the game's). Null when the
    // inbox says it has messages but listed none, or couldn't be read.
    private async Task<int?> NewestMessageIdAsync(ContinueRun run, RunClock clock, bool quiet = false)
    {
        try
        {
            using var limit = Bounded(CancellationToken.None, clock);
            var page = await inbox.GetInboxAsync(false, 0, NewestPage, false, limit.Token);

            if (page.Messages.Count > 0)
            {
                return page.Messages.Max(message => message.Id);
            }

            if (page.Total > 0)
            {
                if (!quiet)
                {
                    run.Notes.Add("The inbox has messages but listed none (the game may be busy), so new messages can't be listed; compare unread counts.");
                }

                return null;
            }

            return 0;
        }
        catch (Exception exception) when (exception is GameUnavailableException or GameIncompatibleException or OperationCanceledException)
        {
            if (!quiet)
            {
                run.Notes.Add($"The newest message before the run couldn't be read ({exception.Message}), so new messages can't be listed; compare unread counts.");
            }

            return null;
        }
    }

    // A warning, never a stop: with the next match today or tomorrow (where the run ends, or where a dry run starts) the
    // starting eleven is read once; empty or incomplete says to apply it again, as the game clears it after some matches.
    private async Task AddLineupWarningAsync(ContinueRun run, FlowSnapshot at, CancellationToken cancellationToken)
    {
        // Busy (e.g. a run that ended in ProcessingTimeout) or in the match itself: the read would only wait out its limit.
        if (at.LiveMatch is true || ContinueRules.IsBusy(at) || at.State is { } state && ContinueRules.MatchFlowStates.Contains(state))
        {
            return;
        }

        // Optional: a cancelled request skips it, so it can't discard a completed run or bypass the cancelled-writes log.
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        try
        {
            var warning = await LineupWarnings.CheckAsync(lineup, at.Date, at.NextMatchDate, TimeSpan.FromSeconds(3), cancellationToken);

            if (warning is not null)
            {
                run.Warnings.Add(warning);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && run.Presses > 0)
        {
            // Cancelled during the read after clicks were made: keep the recorded outcome.
        }
    }

    private async Task AddWhatHappenedAsync(ContinueRun run, RunClock clock)
    {
        if (run.Presses == 0)
        {
            return;
        }

        if (run.NewestMessageBefore is { } newest)
        {
            try
            {
                using var limit = Bounded(CancellationToken.None, clock);
                var page = await inbox.GetInboxAsync(false, 0, NewMessagesRead, false, limit.Token);
                run.NewMessages = page.Messages.Where(message => message.Id > newest).OrderBy(message => message.Id).ToList();

                if (run.NewMessages.Count == page.Messages.Count && page.Total > page.Messages.Count)
                {
                    run.Notes.Add($"More than {NewMessagesRead} messages arrived: only the newest {NewMessagesRead} are listed; read the rest with get_inbox.");
                }
            }
            catch (Exception exception) when (exception is GameUnavailableException or GameIncompatibleException or OperationCanceledException)
            {
                run.Notes.Add($"The new messages couldn't be read after the run ({exception.Message}): use get_inbox.");
            }
        }

        if (run.Before.Date is { } from && run.After.Date is { } to && to > from)
        {
            try
            {
                using var limit = Bounded(CancellationToken.None, clock);
                var fixtures = await matches.GetFixturesAsync(limit.Token);
                run.Results = fixtures.Fixtures.Where(match => match.IsPlayed && match.Date > from && match.Date <= to).OrderBy(match => match.Date).ToList();
            }
            catch (Exception exception) when (exception is GameUnavailableException or OperationCanceledException)
            {
                run.Notes.Add($"The results of the days advanced couldn't be read ({exception.Message}): use get_matches.");
            }
        }
    }
}
