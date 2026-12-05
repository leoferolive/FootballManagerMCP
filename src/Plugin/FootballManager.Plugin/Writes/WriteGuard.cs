using FootballManager.Plugin.Data;

namespace FootballManager.Plugin.Writes;

// Writes change the user's game, so they need an explicit confirm, and are refused unless the game is idle on a screen
// of the career: no save loaded, a game still loading, the Continue button in a state that isn't on WriteRules'
// allow-list (processing, saving, the match flow, anything unknown), or a match being played all refuse. The decision
// itself is WriteRules.Evaluate, which /write-check also serves, so the API's status mirrors this guard rather than
// repeating it. A write that carries expectDate (a long one, begun on that day) is also refused once the game's date
// differs: the user pressed Continue meanwhile.
//
// The game answers the next fixture's IsLiveMatch with true during its match and null otherwise (not false). Without
// a next fixture the path runs through an empty record, which the game never answers: the fixture itself, answered
// as empty, says there's no match then. It comes as null, or after the season's last match as the game's null
// reference record. Anything else unanswered refuses the write: it fails closed.
internal static class WriteGuard
{
    private const string NextFixturePath = "Team.NextFixture";
    private const string LiveMatchPath = "Team.NextFixture.IsLiveMatch";
    private const string ContinueRoot = "continue";
    private const string GameRoot = "game";
    private const string ContinueStatePath = "State";
    private const string DatePath = "CurrentGameDate";
    private const string NullReferenceType = "SI.Bindable.NullReference";

    public static void EnsureConfirmed(bool confirmed)
    {
        if (!confirmed)
        {
            throw new ArgumentException("This changes the game. Repeat the request with confirm=true once the user has agreed.");
        }
    }

    // What the guard read and decided; also the /write-check answer (a read, it writes nothing).
    public sealed record Check(WriteVerdict Verdict, bool SaveLoaded, string? ContinueState, bool? LiveMatch, string? Date);

    public static async Task EnsureAllowedAsync(bool confirmed, TimeSpan timeout, string? expectDate = null)
    {
        EnsureConfirmed(confirmed);

        var check = await CheckAsync(timeout);

        if (!check.Verdict.Allowed)
        {
            throw new ArgumentException(check.Verdict.Reason);
        }

        if (WriteRules.DateChange(expectDate, check.Date) is { } changed)
        {
            throw new ArgumentException(changed);
        }
    }

    public static async Task<Check> CheckAsync(TimeSpan timeout)
    {
        try
        {
            return await ReadAsync(timeout);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            // The binding tree or its roots aren't there yet: the game is still starting or loading a save. What the
            // game said goes in the text, so any other cause of the same exception types isn't passed off as loading.
            return new Check(
                WriteVerdict.Refuse($"The game is still loading (its data isn't up yet: {exception.Message}); try again once the save is open."),
                SaveLoaded: false, ContinueState: null, LiveMatch: null, Date: null);
        }
    }

    private static async Task<Check> ReadAsync(TimeSpan timeout)
    {
        var saveLoaded = await MainThreadDispatcher.RunAsync(() =>
        {
            var human = GameBindings.FindChild(GameBindings.Get().m_root, DataQueries.HumanRoot);

            // The user's manager is a person record once a save is loaded, and a null reference before.
            return human is not null && TypedValueReader.DatabaseIndexOf(GameBindings.ValueOf(human)) is not null;
        });

        if (!saveLoaded)
        {
            return new Check(WriteRules.Evaluate(false, null, null), false, null, null, null);
        }

        var (noFixture, liveAnswered, live, state, date) = await MainThreadDispatcher.RunAcrossFramesAsync(
            StartReads,
            reads => reads.State.PathBindings[0].Received && reads.Date.PathBindings[0].Received
                     && (reads.Human.PathBindings[1].Received || NoFixture(reads.Human.PathBindings[0])),
            reads =>
            {
                var answer = (
                    NoFixture(reads.Human.PathBindings[0]),
                    reads.Human.PathBindings[1].Received,
                    reads.Human.PathBindings[1].Value,
                    reads.State.PathBindings[0].Received ? reads.State.PathBindings[0].Value as string : null,
                    reads.Date.PathBindings[0].Received ? reads.Date.PathBindings[0].Value as string : null);
                reads.Dispose();
                return answer;
            },
            timeout);

        // The game answers true during its match and null otherwise; with no answer and no fixture it's no match.
        bool? liveMatch = liveAnswered ? live is true : noFixture ? false : null;
        return new Check(WriteRules.Evaluate(true, state, liveMatch), true, state, liveMatch, date);
    }

    private static Reads StartReads()
    {
        var human = PropertyRequest.Start(
            GameBindings.ValueOf(GameBindings.FindRoot(DataQueries.HumanRoot)), [NextFixturePath, LiveMatchPath], []);

        try
        {
            var state = PropertyRequest.Start(GameBindings.ValueOf(GameBindings.FindRoot(ContinueRoot)), [ContinueStatePath], []);

            try
            {
                var date = PropertyRequest.Start(GameBindings.ValueOf(GameBindings.FindRoot(GameRoot)), [DatePath], []);
                return new Reads(human, state, date);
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

    private sealed record Reads(PropertyRequest Human, PropertyRequest State, PropertyRequest Date) : IDisposable
    {
        public void Dispose()
        {
            Human.Dispose();
            State.Dispose();
            Date.Dispose();
        }
    }

    private static bool NoFixture(PropertyBinding fixture)
    {
        return fixture.Received
               && (fixture.Value is null
                   || fixture.Value is IReadOnlyDictionary<string, object?> record
                   && record.Count == 1
                   && record.TryGetValue("$type", out var type)
                   && type as string == NullReferenceType);
    }
}
