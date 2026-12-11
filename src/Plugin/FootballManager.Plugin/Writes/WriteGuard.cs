using FootballManager.Plugin.Data;

namespace FootballManager.Plugin.Writes;

// Writes change the user's game, so they need an explicit confirm, and are refused unless the game is idle on a screen
// of the career: no save loaded, a game still loading, the Continue button in a state that isn't on WriteRules'
// allow-list (processing, saving, the match flow, anything unknown), or a match being played all refuse. The decision
// itself is WriteRules.Evaluate, which /write-check also serves, so the API's status mirrors this guard rather than
// repeating it. A write that carries expectDate (a long one, begun on that day) is also refused once the game's date
// differs: the user pressed Continue meanwhile.
//
// The check runs a few frames before the write, and the write itself prepares over more frames (resolving the source
// and the value, opening its request). So the guard's bindings stay bound for the whole operation in a WriteLatch, and
// the main-thread callback that mutates calls latch.Verify() right before writing. Verify reads, synchronously, the
// last values the game sent to those bindings (they update through the game's callbacks, a few frames after a
// change), so the window shrinks to that update delay rather than closing: a Continue clicked in the last frames
// before the write may still get through.
//
// A live match is read from two bindings, any true meaning live (WriteRules.Resolve): the game's IsDuringMatch (root
// Game; the next fixture's flag stays false while a match shows as MatchLoading, seen live in FM 27.1.1) and the next
// fixture's IsLiveMatch. Live it answered false while idle and true all through a match, but slowly: usually 110-170 ms,
// with peaks of 665-978 ms at transitions (978 ms at the opening whistle, in CanContinue, where it read true). So it is
// waited for up to DuringMatchDeadlineMs; unanswered with the fixture flag false, only the idle states
// (WriteRules.DegradedIdleStates) go through, CanContinue only when no fixture is ahead, and the rest are refused (a
// warning is logged); unanswered with the fixture flag unknown refuses.
//
// The game answers the next fixture's IsLiveMatch with true during its match and null otherwise (not false). Without
// a next fixture the path runs through an empty record, which the game never answers: the fixture itself, answered
// as empty, says there's no match then. It comes as null, or after the season's last match as the game's null
// reference record. Anything else unanswered refuses the write: it fails closed.
internal static class WriteGuard
{
    private const string NextFixturePath = "Team.NextFixture";
    private const string LiveMatchPath = "Team.NextFixture.IsLiveMatch";
    private const string FixtureDatePath = "Team.NextFixture.FixtureDate";
    // The user's own team, whatever Human.Team was switched to by another tool (TeamConstants.OwnTeam).
    private const string OwnFixturePath = "Club.MainTeam.NextFixture";
    private const string OwnFixtureDatePath = "Club.MainTeam.NextFixture.FixtureDate";
    private const string ContinueRoot = "continue";
    private const string GameRoot = "game";
    private const string ContinueStatePath = "State";
    private const string DatePath = "CurrentGameDate";
    private const string DuringMatchPath = "IsDuringMatch";
    // How long IsDuringMatch is waited for, so the other reads aren't held for the whole timeout by it. Measured live
    // over a whole match day: 110-170 ms usually, peaks of 665-978 ms in transitions (978 ms at the opening whistle).
    // 2000 ms leaves a margin of twice the worst peak, and is under the 3000 ms /write-check timeout (and the status's 5000 ms read).
    private const int DuringMatchDeadlineMs = 2000;
    private const string NullReferenceType = "SI.Bindable.NullReference";

    public static void EnsureConfirmed(bool confirmed)
    {
        if (!confirmed)
        {
            throw new ArgumentException("This changes the game. Repeat the request with confirm=true once the user has agreed.");
        }
    }

    // What the guard read and decided; also the /write-check answer (a read, it writes nothing).
    public sealed record Check(WriteVerdict Verdict, bool SaveLoaded, string? ContinueState, bool? LiveMatch, string? Date, bool DuringMatchAnswered = true,
        string? NextFixtureDate = null, bool NoFixture = false, string? OwnFixtureDate = null, bool OwnNoFixture = false)
    {
        public WriteRules.FixtureDay ContextFixture => new(NextFixtureDate, NoFixture);

        public WriteRules.FixtureDay OwnFixture => new(OwnFixtureDate, OwnNoFixture);
    }

    /// <summary>
    /// Checks that a write is allowed now and returns the latch that keeps the guard's bindings bound until disposed.
    /// The write calls <see cref="WriteLatch.Verify"/> on the main thread right before it mutates the game.
    /// </summary>
    // continueRule: for /continue only, adds the pre-match and match-day refusals (WriteRules.ContinueRefusal), and
    // waits for the next fixture's date too.
    public static async Task<WriteLatch> AcquireAsync(bool confirmed, TimeSpan timeout, string? expectDate = null, ContinueRule? continueRule = null)
    {
        EnsureConfirmed(confirmed);

        Check check;
        GuardReads? reads;

        try
        {
            (check, reads) = await ReadAsync(timeout, keep: true, continueRule is not null, continueRule?.ExpectState);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            throw new ArgumentException(LoadingReason(exception));
        }

        var latch = new WriteLatch(reads, expectDate ?? check.Date, continueRule);

        try
        {
            if (!check.Verdict.Allowed)
            {
                throw new ArgumentException(check.Verdict.Reason);
            }

            if (WriteRules.DateChange(expectDate, check.Date) is { } changed)
            {
                throw new ArgumentException(changed);
            }

            if (continueRule is not null
                && WriteRules.ContinueRefusal(check.ContinueState, check.LiveMatch, check.Date, check.ContextFixture, check.OwnFixture, continueRule.ExpectState) is { } refused)
            {
                throw new ArgumentException(refused);
            }

            return latch;
        }
        catch
        {
            // DisposeAsync never throws, so the refusal below it isn't hidden.
            await latch.DisposeAsync();
            throw;
        }
    }

    public static async Task<Check> CheckAsync(TimeSpan timeout, bool needFixtureDate = false, string? expectState = null)
    {
        try
        {
            return (await ReadAsync(timeout, keep: false, needFixtureDate, expectState)).Check;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return new Check(WriteVerdict.Refuse(LoadingReason(exception)), SaveLoaded: false, ContinueState: null, LiveMatch: null, Date: null, DuringMatchAnswered: false);
        }
    }

    // The binding tree or its roots aren't there yet: the game is still starting or loading a save. What the game said
    // goes in the text, so any other cause of the same exception types isn't passed off as loading.
    private static string LoadingReason(Exception exception)
    {
        return $"The game is still loading (its data isn't up yet: {exception.Message}); try again once the save is open.";
    }

    // With keep, the reads stay bound for the caller (a WriteLatch) to dispose; otherwise they're disposed here.
    private static async Task<(Check Check, GuardReads? Reads)> ReadAsync(TimeSpan timeout, bool keep, bool needFixtureDate, string? expectState = null)
    {
        var saveLoaded = await MainThreadDispatcher.RunAsync(() =>
        {
            var human = GameBindings.FindChild(GameBindings.Get().m_root, DataQueries.HumanRoot);

            // The user's manager is a person record once a save is loaded, and a null reference before.
            return human is not null && TypedValueReader.DatabaseIndexOf(GameBindings.ValueOf(human)) is not null;
        });

        if (!saveLoaded)
        {
            return (new Check(WriteRules.Evaluate(false, null, null, false), false, null, null, null, DuringMatchAnswered: false), null);
        }

        // Kept apart from the result so that a failure while polling (the request expired) still disposes what was
        // started: RunAcrossFramesAsync discards finish's result when polling throws. The teardown is queued on the
        // main thread, so it runs once that thread does (right away unless the game is stalled).
        GuardReads? started = null;
        (GuardReads Reads, string? State, string? Date, WriteRules.LiveSignal Live, string? FixtureDate, string? OwnDate, bool OwnNone) read;
        var clock = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            read = await MainThreadDispatcher.RunAcrossFramesAsync(
                () => started = StartReads(),
                reads =>
                    reads.State.PathBindings[0].Received && reads.Game.PathBindings[0].Received
                    && WriteRules.LiveReadsDone(
                        reads.State.PathBindings[0].Value as string,
                        reads.Game.PathBindings[1].Received,
                        reads.Human.PathBindings[1].Received || NoFixture(reads.Human.PathBindings[0]),
                        clock.ElapsedMilliseconds,
                        DuringMatchDeadlineMs)
                    && WriteRules.FixtureDatesDone(
                        needFixtureDate,
                        reads.State.PathBindings[0].Value as string,
                        expectState,
                        reads.Human.PathBindings[2].Received,
                        NoFixture(reads.Human.PathBindings[0]),
                        reads.Human.PathBindings[4].Received,
                        NoFixture(reads.Human.PathBindings[3]),
                        clock.ElapsedMilliseconds,
                        DuringMatchDeadlineMs),
                reads =>
                {
                    try
                    {
                        return (
                            reads,
                            reads.State.PathBindings[0].Received ? reads.State.PathBindings[0].Value as string : null,
                            reads.Game.PathBindings[0].Received ? reads.Game.PathBindings[0].Value as string : null,
                            LiveMatchOf(reads),
                            FixtureDateOf(reads),
                            OwnFixtureDateOf(reads),
                            NoFixture(reads.Human.PathBindings[3]));
                    }
                    finally
                    {
                        if (!keep)
                        {
                            reads.Dispose();
                        }
                    }
                },
                timeout);
        }
        catch
        {
            if (keep && started is { } orphan)
            {
                try
                {
                    await MainThreadDispatcher.RunTeardownAsync(() =>
                    {
                        orphan.Dispose();
                        return true;
                    });
                }
                catch (Exception exception)
                {
                    // The polling error below is the one worth reporting.
                    WriteLatch.Log.LogWarning($"Couldn't release the write guard's bindings: {exception.Message}");
                }
            }

            throw;
        }

        if (read.Live.DuringUnanswered)
        {
            WriteLatch.Log.LogWarning("The game didn't answer IsDuringMatch; the live match rests on the next fixture's flag, and only the idle states are let through.");
        }

        return (
            new Check(
                WriteRules.Evaluate(true, read.State, read.Live.Live, read.Live.DuringUnanswered, read.Live.NoFixture), true, read.State, read.Live.Live, read.Date,
                WriteRules.DuringAnswered(read.Live), read.FixtureDate, read.Live.NoFixture, read.OwnDate, read.OwnNone),
            keep ? read.Reads : null);
    }

    // The game answers true during its match and null otherwise; with no answer and no fixture it's no match.
    // Reads the bindings' last values: main thread only.
    internal static WriteRules.LiveSignal LiveMatchOf(GuardReads reads)
    {
        var live = reads.Human.PathBindings[1];
        var during = reads.Game.PathBindings[1];

        return WriteRules.Resolve(
            live.Received ? live.Value is true : NoFixture(reads.Human.PathBindings[0]) ? false : null,
            during.Received ? during.Value is true : null,
            NoFixture(reads.Human.PathBindings[0]));
    }

    // The next fixture's date as last received; null when unanswered or there is no fixture. Main thread only.
    internal static string? FixtureDateOf(GuardReads reads)
    {
        var date = reads.Human.PathBindings[2];
        return date.Received ? date.Value as string : null;
    }

    internal static string? OwnFixtureDateOf(GuardReads reads)
    {
        var date = reads.Human.PathBindings[4];
        return date.Received ? date.Value as string : null;
    }

    // What /continue needs from the reads on top of the guard's: both teams' next fixtures (main thread only).
    internal static (WriteRules.FixtureDay Context, WriteRules.FixtureDay Own) FixturesOf(GuardReads reads)
    {
        return (new(FixtureDateOf(reads), NoFixture(reads.Human.PathBindings[0])), new(OwnFixtureDateOf(reads), NoFixture(reads.Human.PathBindings[3])));
    }

    private static GuardReads StartReads()
    {
        var human = PropertyRequest.Start(
            GameBindings.ValueOf(GameBindings.FindRoot(DataQueries.HumanRoot)), [NextFixturePath, LiveMatchPath, FixtureDatePath, OwnFixturePath, OwnFixtureDatePath], []);

        try
        {
            var state = PropertyRequest.Start(GameBindings.ValueOf(GameBindings.FindRoot(ContinueRoot)), [ContinueStatePath], []);

            try
            {
                var game = PropertyRequest.Start(GameBindings.ValueOf(GameBindings.FindRoot(GameRoot)), [DatePath, DuringMatchPath], []);
                return new GuardReads(human, state, game);
            }
            catch
            {
                state.Dispose();
                throw;
            }
        }
        catch
        {
            human.Dispose();
            throw;
        }
    }

    internal static bool NoFixture(PropertyBinding fixture)
    {
        return fixture.Received
               && (fixture.Value is null
                   || fixture.Value is IReadOnlyDictionary<string, object?> record
                   && record.Count == 1
                   && record.TryGetValue("$type", out var type)
                   && type as string == NullReferenceType);
    }
}

// The guard's bindings, kept bound for the whole write so the callback that mutates the game can read what the game
// holds at that very moment. None (a dry run, which writes nothing) verifies nothing.
internal sealed class WriteLatch : IAsyncDisposable
{
    public static readonly WriteLatch None = new(null, null, null);

    private readonly GuardReads? _reads;
    private readonly string? _expectedDate;
    private readonly ContinueRule? _continueRule;
    private bool _disposed;

    public WriteLatch(GuardReads? reads, string? expectedDate, ContinueRule? continueRule = null)
    {
        _reads = reads;
        _expectedDate = expectedDate;
        _continueRule = continueRule;
    }

    /// <summary>
    /// Call from the main-thread callback that mutates the game, right before it does: reads the bound Continue state,
    /// live-match flag and date synchronously and throws (so nothing is written) if the write would no longer be let
    /// through, or the date is no longer the one the write began on. They are the last values the game sent, which
    /// trail a click by a few frames, so this narrows the window rather than closing it. A binding the game never
    /// answered refuses.
    /// </summary>
    public void Verify()
    {
        if (_reads is null)
        {
            return;
        }

        var state = _reads.State.PathBindings[0];
        var date = _reads.Game.PathBindings[0];

        var live = WriteGuard.LiveMatchOf(_reads);

        // The fixtures are read only for /continue, as before LatchRefusal existed: other writes never touch them.
        (string? ExpectState, WriteRules.FixtureDay Context, WriteRules.FixtureDay Own)? continueCheck = null;

        if (_continueRule is not null)
        {
            var (context, own) = WriteGuard.FixturesOf(_reads);
            continueCheck = (_continueRule.ExpectState, context, own);
        }

        var reason = WriteRules.LatchRefusal(
            state.Received ? state.Value as string : null,
            live.Live,
            _expectedDate,
            date.Received ? date.Value as string : null,
            live.DuringUnanswered,
            live.NoFixture,
            continueCheck);

        if (reason is not null)
        {
            throw new ArgumentException(reason);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_reads is null || _disposed)
        {
            return;
        }

        _disposed = true;

        // Cleanup after a write that already happened (or after a refusal) must not turn into an error of its own.
        try
        {
            await MainThreadDispatcher.RunTeardownAsync(() =>
            {
                _reads.Dispose();
                return true;
            });
        }
        catch (Exception exception)
        {
            Log.LogWarning($"Couldn't release the write guard's bindings: {exception.Message}");
        }
    }

    internal static readonly BepInEx.Logging.ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("MCPFM.WriteLatch");
}

// /continue's extra rule: expectState is the state the caller saw (any other state refuses), null for none.
internal sealed record ContinueRule(string? ExpectState);

internal sealed record GuardReads(PropertyRequest Human, PropertyRequest State, PropertyRequest Game) : IDisposable
{
    public void Dispose()
    {
        Human.Dispose();
        State.Dispose();
        Game.Dispose();
    }
}
