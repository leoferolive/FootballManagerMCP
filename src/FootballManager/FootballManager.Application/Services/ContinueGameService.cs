using System.Diagnostics;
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
public sealed record ContinueTimings(TimeSpan Poll, TimeSpan NoEffectGrace, TimeSpan ProcessingTimeout, TimeSpan Budget)
{
    // Seen live: Processing reads took up to 3.4 s each, a day's processing a few seconds, an autosave longer.
    public static readonly ContinueTimings Default = new(
        TimeSpan.FromMilliseconds(400), TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(90), TimeSpan.FromMinutes(5));
}

// The loop (press, wait for the game to settle, read, decide) lives here, away from the HTTP, so each stop condition
// is tested with a fake game. The one rule that matters most: Continue is never pressed twice without having seen the
// first click take effect, so a game that is slow to show it is waited for, not clicked again.
public class ContinueGameService(
    IGameFlowClient flow,
    IInboxGameClient inbox,
    IMatchesGameClient matches,
    ILogger<ContinueGameService>? logger = null,
    ContinueTimings? timings = null) : IContinueGameService
{
    public const int DefaultMaxPresses = 30;
    public const int MaxPressesLimit = 100;
    public const int MaxDays = 60;
    private const int NewMessagesRead = 20;

    private readonly ContinueTimings _timings = timings ?? ContinueTimings.Default;

    public async Task<Result<ContinueRun>> ContinueAsync(
        string? until, string? date, int? maxPresses, bool apply, CancellationToken cancellationToken = default,
        Func<string, bool>? planMatches = null)
    {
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

        FlowSnapshot before;

        try
        {
            before = await flow.ReadAsync(cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<ContinueRun>(new GameUnavailableError(exception.Message));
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

            if (first.Action == ContinueAction.Wait)
            {
                run.Notes.Add("The game is busy now: ask again when it is idle (state CanContinue).");
            }

            return Result.Ok(run);
        }

        if (planMatches is not null && !planMatches(run.StepKey))
        {
            return Result.Fail<ContinueRun>(new PlanChangedError(
                "The game's flow (its date, Continue state, messages or next match) or the request changed since the dry run. " +
                "Nothing was pressed: run the dry run again and show the user the new plan."));
        }

        await RunAsync(run, mode, target, cap, cancellationToken);
        await AddWhatHappenedAsync(run);

        if (cancellationToken.IsCancellationRequested && run.Presses > 0)
        {
            CancelledWrites.Log(logger, "continue_game", run.Summary,
                [$"{run.Presses} click(s), game now at {run.After.Date:yyyy-MM-dd} in state {run.After.State}"], run.Notes);
        }

        return Result.Ok(run);
    }

    private async Task RunAsync(ContinueRun run, ContinueUntil mode, DateOnly? target, int cap, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        var baseline = run.Before.Unread ?? 0;
        run.NewestMessageBefore = await NewestMessageIdAsync(run);

        var snapshot = run.Before;

        while (true)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                Stop(run, ContinueStop.Cancelled, "The client cancelled the request: no more clicks were made.");
                return;
            }

            var verdict = ContinueRules.Decide(snapshot, mode, target, cap, run.Presses, baseline);

            if (verdict.Action == ContinueAction.Stop)
            {
                Stop(run, verdict.Reason, verdict.Detail);
                return;
            }

            if (clock.Elapsed > _timings.Budget)
            {
                Stop(run, ContinueStop.TimeBudget, $"The run took longer than {_timings.Budget.TotalSeconds:0} s: stopped between clicks.");
                return;
            }

            if (verdict.Action == ContinueAction.Wait)
            {
                // Only reached before the first click (or after a settle that ended early): wait it out, never press.
                var settled = await SettleAsync(snapshot, awaitChange: false, cancellationToken);

                if (settled.Outcome != SettleOutcome.Settled)
                {
                    Stop(run, ContinueStop.ProcessingTimeout, $"The game kept working (state {settled.Snapshot.State}) past {_timings.ProcessingTimeout.TotalSeconds:0} s: nothing more was pressed.");
                    run.After = settled.Snapshot;
                    return;
                }

                snapshot = settled.Snapshot;
                run.After = snapshot;
                continue;
            }

            // The click. Not cancellable once decided: half a click doesn't exist, and the loop checks the token above.
            run.Presses++;

            try
            {
                await flow.PressAsync(CancellationToken.None);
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

            var after = await SettleAsync(snapshot, awaitChange: true, cancellationToken);
            run.After = after.Snapshot;

            switch (after.Outcome)
            {
                case SettleOutcome.NoEffect:
                    run.NotConfirmed++;
                    run.Notes.Add($"Click {run.Presses} showed no effect (state, date and messages unchanged) in {_timings.NoEffectGrace.TotalSeconds:0} s: it may take effect later. Check the game before pressing again.");
                    Stop(run, ContinueStop.NoEffect, "A click showed no effect: nothing more was pressed.");
                    return;
                case SettleOutcome.Timeout:
                    run.NotConfirmed++;
                    run.Notes.Add($"Click {run.Presses} took effect, but the game was still working (state {after.Snapshot.State}) after {_timings.ProcessingTimeout.TotalSeconds:0} s.");
                    Stop(run, ContinueStop.ProcessingTimeout, "The game kept processing: nothing more was pressed. Ask again when it is idle.");
                    return;
                default:
                    run.Settled++;
                    snapshot = after.Snapshot;
                    break;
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
        Timeout
    }

    private readonly record struct Settled(SettleOutcome Outcome, FlowSnapshot Snapshot);

    // Waits for the game after a click: first for the click to show (a change in the state, the date or the messages),
    // then for the game to stop working and answer everything. A game that doesn't answer is taken as working: that is
    // what a processing game does. With awaitChange false (waiting out a game found busy) only the second part runs.
    private async Task<Settled> SettleAsync(FlowSnapshot pre, bool awaitChange, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        var seenChange = !awaitChange;
        var last = pre;

        while (true)
        {
            await Task.Delay(_timings.Poll, CancellationToken.None);

            FlowSnapshot? now = null;

            try
            {
                now = await flow.ReadAsync(CancellationToken.None);
            }
            catch (GameUnavailableException)
            {
                // A processing game answers late or not at all.
                seenChange = true;
            }

            if (now is not null)
            {
                last = now;

                if (ContinueRules.Changed(pre, now))
                {
                    seenChange = true;
                }

                if (seenChange && !ContinueRules.IsBusy(now) && (now.IsComplete || ContinueRules.StopsWithoutDetail(now)))
                {
                    return new Settled(SettleOutcome.Settled, now);
                }
            }

            if (!seenChange && clock.Elapsed >= _timings.NoEffectGrace)
            {
                return new Settled(SettleOutcome.NoEffect, last);
            }

            if (clock.Elapsed >= _timings.ProcessingTimeout)
            {
                return new Settled(SettleOutcome.Timeout, last);
            }
        }
    }

    private static string WouldStopAt(ContinueUntil mode, DateOnly? target, int cap)
    {
        return mode switch
        {
            ContinueUntil.NextStep => "It would press once and report.",
            ContinueUntil.Date => $"It would press up to {cap} time(s) until {target:yyyy-MM-dd}, stopping earlier at a new message, a message needing an answer, an unknown state or the user's match day.",
            ContinueUntil.NextMatch => $"It would press up to {cap} time(s) until the eve of the user's next match, stopping earlier at a new message, a message needing an answer or an unknown state.",
            _ => $"It would press up to {cap} time(s), stopping at the first new message, message needing an answer, unknown state, or the eve or day of the user's next match."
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

    private async Task<int?> NewestMessageIdAsync(ContinueRun run)
    {
        try
        {
            var newest = await inbox.GetInboxAsync(false, 0, 1, false, CancellationToken.None);
            return newest.Messages.Count > 0 ? newest.Messages[0].Id : 0;
        }
        catch (Exception exception) when (exception is GameUnavailableException or GameIncompatibleException)
        {
            run.Notes.Add($"The newest message before the run couldn't be read ({exception.Message}), so new messages can't be listed; compare unread counts.");
            return null;
        }
    }

    private async Task AddWhatHappenedAsync(ContinueRun run)
    {
        if (run.Presses == 0)
        {
            return;
        }

        if (run.NewestMessageBefore is { } newest)
        {
            try
            {
                var page = await inbox.GetInboxAsync(false, 0, NewMessagesRead, false, CancellationToken.None);
                run.NewMessages = page.Messages.Where(message => message.Id > newest).OrderBy(message => message.Id).ToList();

                if (run.NewMessages.Count == page.Messages.Count && page.Total > page.Messages.Count)
                {
                    run.Notes.Add($"More than {NewMessagesRead} messages arrived: only the newest {NewMessagesRead} are listed; read the rest with get_inbox.");
                }
            }
            catch (Exception exception) when (exception is GameUnavailableException or GameIncompatibleException)
            {
                run.Notes.Add($"The new messages couldn't be read after the run ({exception.Message}): use get_inbox.");
            }
        }

        if (run.Before.Date is { } from && run.After.Date is { } to && to > from)
        {
            try
            {
                var fixtures = await matches.GetFixturesAsync(CancellationToken.None);
                run.Results = fixtures.Fixtures.Where(match => match.IsPlayed && match.Date > from && match.Date <= to).OrderBy(match => match.Date).ToList();
            }
            catch (GameUnavailableException exception)
            {
                run.Notes.Add($"The results of the days advanced couldn't be read ({exception.Message}): use get_matches.");
            }
        }
    }
}
