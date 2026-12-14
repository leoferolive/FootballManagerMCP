using System.Collections.Concurrent;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Matches;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Matches;
using FootballManager.Infrastructure.Dtos.Tactics;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Infrastructure.Clients;

// Reads the match in progress through the MCPFM plugin: one read of whether a match is being played, then the match
// itself and three lists (the match players, and each side's players' numbers) together, and the match players once more with the Tactic
// as reference (the substitutes' roles, #143): six small reads in all (four
// with includePlayers false). Should the game not answer a list's items in one go, they are read one by one, at most
// IndexedReadsAtOnce at a time across all the lists and within SlowPathDeadline in all; that path is slow and says so.
internal sealed class LiveMatchBridgeClient(
    GameBridge bridge, GameVocabulary vocabulary, TeamInstructionReader teamInstructionReader, LiveMatchPositionMemory memory) : ILiveMatchGameClient
{
    // The reads one by one, should the game not answer a list's items, go this many at a time (all lists together).
    private const int IndexedReadsAtOnce = 6;

    /// <summary>The reads one by one must be done within this long (from the first of them); what isn't read by then is an empty row.</summary>
    internal TimeSpan SlowPathDeadline { get; init; } = TimeSpan.FromSeconds(20);

    public async Task<LiveMatch> GetLiveMatchAsync(bool includePlayers = true, CancellationToken cancellationToken = default)
    {
        // Seen live only through the match: the game's flag was never captured through /get, so it may not answer at all.
        // Busy, that is the caller's to hear; idle and unsaid, the match itself is tried anyway.
        bool? during = null;

        try
        {
            during = (await bridge.GetRecordAsync<BridgeDuringMatchDto>(
                BridgeQuery.FromGame().Props([LiveMatchConstants.IsDuringMatch]), cancellationToken)).Values.IsDuringMatch;
        }
        catch (GameUnavailableException)
        {
            if (await bridge.BusyMessageAsync(cancellationToken) is { } busy)
            {
                throw new GameUnavailableException(busy);
            }

            // Idle: the match read below says what is wrong (an unreachable game fails it the same way).
        }

        if (during == false)
        {
            memory.Clear();
            return LiveMatches.None(LiveMatches.NoMatch);
        }

        if (during is null && await bridge.BusyMessageAsync(cancellationToken) is { } busyMessage)
        {
            throw new GameUnavailableException(busyMessage);
        }

        BridgeRecordDto<BridgeLiveMatchDto> match;

        try
        {
            match = await bridge.GetRecordAsync<BridgeLiveMatchDto>(
                BridgeQuery.FromLiveMatch().Props(LiveMatchConstants.MatchProps), cancellationToken);
        }
        catch (GameUnavailableException exception) when (NoMatchRoot(exception))
        {
            // A match going on without its screen has no "Match" to read; a busy game is the caller's to ask again about.
            if (await bridge.BusyMessageAsync(cancellationToken) is not null)
            {
                throw;
            }

            memory.Clear();

            return LiveMatches.None(during is null
                ? $"{LiveMatches.NoMatch} (The game didn't say whether a match is in progress, and has no match screen to read. The game said: {exception.Message})"
                : $"{LiveMatches.NoScreen} (The game said: {exception.Message})");
        }

        // A match that answers nothing of its clock, period or score is the game busy, not a match with no data.
        if (match.Values.Clock is null && match.Values.Period is null && match.Values.HomeScore is null)
        {
            if (await bridge.BusyMessageAsync(cancellationToken) is { } busy)
            {
                throw new GameUnavailableException(busy);
            }

            // The Match root answers but says nothing: the game is mid-match and slow, not without a match (inMatch false
            // would stop the caller's polling); only an absent root (above) is no match.
            throw new GameUnavailableException("The game sent nothing of the match (it may be busy processing). Ask again in a moment.");
        }

        using var slow = new SlowPath(cancellationToken, SlowPathDeadline);

        var players = includePlayers
            ? ReadRowsAsync(LiveMatchConstants.Players, ".player", LiveMatchConstants.PlayerProps,
                LiveMatchConstants.OfPlayer, 2 * LiveMatchConstants.SquadSize, slow, cancellationToken)
            : Task.FromResult<List<BridgeRecordDto<BridgeRowValues>>>([]);
        var home = ReadRowsAsync(LiveMatchConstants.HomeStats, "", LiveMatchConstants.StatsProps,
            path => path, LiveMatchConstants.SquadSize, slow, cancellationToken);
        var away = ReadRowsAsync(LiveMatchConstants.AwayStats, "", LiveMatchConstants.StatsProps,
            path => path, LiveMatchConstants.SquadSize, slow, cancellationToken);

        var tactic = includePlayers ? ReadTacticAsync(cancellationToken) : Task.FromResult<(LiveMatchTactic?, List<string>)>((null, []));

        var substitutes = includePlayers ? ReadSubstituteRolesAsync(cancellationToken) : Task.FromResult<List<SubstituteRole>?>(null);

        await Task.WhenAll(players, home, away, tactic, substitutes);

        var warnings = new List<string>();
        warnings.AddRange(slow.Warnings);

        var matchPlayers = await Checked(await players, "match players", LiveMatchConstants.PlayerName, includePlayers, warnings, cancellationToken);
        var homeStats = await Checked(await home, "home players' numbers", LiveMatchConstants.StatsName, true, warnings, cancellationToken);
        var awayStats = await Checked(await away, "away players' numbers", LiveMatchConstants.StatsName, true, warnings, cancellationToken);

        var (liveTactic, tacticWarnings) = await tactic;

        warnings.AddRange(tacticWarnings);

        var key = LiveMatchPositionMemory.KeyOf(
            match.Values.HomeTeamName, match.Values.AwayTeamName, match.Values.Kickoff, match.Values.Competition);
        var seen = includePlayers ? memory.Snapshot(key, LiveMatches.Minute(match.Values.Clock)) : null;
        var built = LiveMatches.Build(match.Values, matchPlayers.All, homeStats, awayStats, warnings, seen);

        var substituteRoles = await substitutes;

        if (includePlayers)
        {
            memory.Record(key, built, substituteRoles);
        }

        built.Tactic = liveTactic;
        LiveMatches.AlignLineup(built, warnings, substituteRoles);
        return built;
    }

    // The tactic in use in the match, read from the match's own "Tactic" (the saved one stays what it was before the
    // kick-off). Not essential to the answer: a read the game doesn't answer is a warning, the busy game the caller's to hear.
    private async Task<(LiveMatchTactic? Tactic, List<string> Warnings)> ReadTacticAsync(CancellationToken cancellationToken)
    {
        try
        {
            var keys = await vocabulary.KeysAsync(cancellationToken);

            var whole = bridge.GetRecordAsync<BridgeLiveTacticDto>(Tactic().Props(LiveMatchConstants.TacticProps), cancellationToken);
            var inPossession = FormationAsync(true, cancellationToken);
            var outOfPossession = FormationAsync(false, cancellationToken);
            var withBall = LineupAsync(true, cancellationToken);
            var withoutBall = LineupAsync(false, cancellationToken);
            var instructions = InstructionsAsync(cancellationToken);

            await Task.WhenAll(whole, inPossession, outOfPossession, withBall, withoutBall, instructions);

            var values = (await whole).Values;

            if (values.MentalityId is null && values.Name is null)
            {
                throw new GameUnavailableException("The game sent nothing of the match's tactic.");
            }

            var ball = (await withBall).Items;
            var noBall = (await withoutBall).Items;
            var outOfPossessionAt = OutOfPossessionSlots(ball, noBall);
            var (teamInstructions, instructionWarnings) = await instructions;

            return (new LiveMatchTactic
            {
                Name = values.Name,
                Mentality = values.MentalityId is { } id ? keys.Mentalities.GetValueOrDefault(id) : null,
                MentalityName = values.MentalityName,
                FormationInPossession = Formation(await inPossession, keys),
                FormationOutOfPossession = Formation(await outOfPossession, keys),
                SubstitutionsRemaining = values.SubsRemaining,
                StoppagesRemaining = values.StoppagesRemaining,
                TeamInstructions = teamInstructions,
                Lineup = Enumerable.Range(0, Math.Max(ball.Count, noBall.Count)).Select(slot => new LiveMatchLineupSlot
                {
                    Slot = slot,
                    Player = (slot < ball.Count ? ball[slot].Values : null)?.PlayerName ?? (slot < noBall.Count ? noBall[slot].Values.PlayerName : null),
                    InPossession = Role(slot < ball.Count ? ball[slot].Values : null, keys.InPossessionRoles),
                    OutOfPossession = Role(outOfPossessionAt.GetValueOrDefault(slot) is { } at && at < noBall.Count ? noBall[at].Values : null, keys.OutOfPossessionRoles)
                }).ToList()
            }, instructionWarnings);
        }
        catch (GameUnavailableException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The game busy is the caller's to hear, as for the rest of the match.
            if (await bridge.BusyMessageAsync(cancellationToken) is { } busy)
            {
                throw new GameUnavailableException(busy);
            }

            return (null, [$"The tactic in use in the match couldn't be read, so it is missing from the answer. The game said: {exception.Message}"]);
        }
    }

    // The position and role (with the ball) of each of the user's players who came on, read from the match players with the match's
    // Tactic as a reference (#143): the lineup slot of a substitute has them zeroed. One extra list read, not essential: whatever
    // goes wrong (the game not answering, busy, the keys unread) is no substitute roles, and the lineup is built as without them.
    private async Task<List<SubstituteRole>?> ReadSubstituteRolesAsync(CancellationToken cancellationToken)
    {
        try
        {
            var keys = await vocabulary.KeysAsync(cancellationToken);
            var read = await bridge.GetListAsync<BridgeRowValues>(
                BridgeQuery.FromLiveMatch().List(LiveMatchConstants.Players).Ref(LiveMatchConstants.Tactic, LiveMatchConstants.Tactic)
                    .WithHumanAndTeam().Props(LiveMatchConstants.SubstituteProps.Select(LiveMatchConstants.OfPlayer)),
                cancellationToken, gapsExpected: true);

            var found = new List<SubstituteRole>();
            var names = new List<string>();

            foreach (var item in read.Items)
            {
                var row = item.Values;
                var name = row.Text(LiveMatchConstants.PlayerName);

                // The opponent's players have no place in the user's selection (-1); so have no one here but the user's own.
                if (string.IsNullOrWhiteSpace(name) || row.Int(LiveMatchConstants.SlotIndex) is not >= 0)
                {
                    continue;
                }

                names.Add(name);

                var bits = row.ULong(LiveMatchConstants.PlayerPosition) ?? 0;

                if (!row.Flag(LiveMatchConstants.SubbedOn) || bits == 0)
                {
                    continue;
                }

                var role = row.ULong(LiveMatchConstants.PlayerRole) is > 0 and var mask ? keys.InPossessionRoles.GetValueOrDefault(mask) : null;

                found.Add(new SubstituteRole(
                    name, new LiveMatchRole { Position = PositionMasks.ToPosition(bits), Role = role }, row.Int(LiveMatchConstants.CameOnMinute)));
            }

            // A name twice among the user's own players can't tell whose row is whose: those are left out.
            return found.Where(sub => names.Count(name => string.Equals(name, sub.Name, StringComparison.OrdinalIgnoreCase)) == 1).ToList();
        }
        catch (GameUnavailableException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static BridgeQuery Tactic() => BridgeQuery.FromLiveMatch().Base(LiveMatchConstants.Tactic).WithHumanAndTeam();

    private Task<BridgeRecordDto<BridgeFormationDto>> FormationAsync(bool inPossession, CancellationToken cancellationToken)
    {
        return bridge.GetRecordAsync<BridgeFormationDto>(
            Tactic().Context(TacticConstants.InPossession, inPossession).Props([TacticConstants.FormationName, TacticConstants.Formation]),
            cancellationToken);
    }

    private Task<BridgeListDto<BridgeLiveLineupSlotDto>> LineupAsync(bool inPossession, CancellationToken cancellationToken)
    {
        return bridge.GetListAsync<BridgeLiveLineupSlotDto>(
            Tactic()
                .Context(TacticConstants.InPossession, inPossession)
                .Each(TacticConstants.TeamSelectionIndex, 0, LiveMatchConstants.LineupSize - 1)
                .Props([TacticConstants.LineupPlayerName, TacticConstants.PositionValue, TacticConstants.RoleValue]),
            cancellationToken);
    }

    // Read apart from the rest of the tactic: without the game's instruction catalog (its tactics screen not yet opened
    // this session) the other fields still stand, and the instructions are missing with a warning.
    private async Task<(Dictionary<string, string?> Instructions, List<string> Warnings)> InstructionsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var read = await teamInstructionReader.ReadAsync(Tactic(), cancellationToken);
            return (read.ToDictionary(instruction => instruction.Key, instruction => instruction.Current), []);
        }
        catch (GameUnavailableException exception) when (!cancellationToken.IsCancellationRequested)
        {
            return ([], [$"The team instructions in use in the match couldn't be read, so they are missing from the answer. The game said: {exception.Message}"]);
        }
    }

    private static LiveMatchFormation? Formation(BridgeRecordDto<BridgeFormationDto> read, TacticKeys keys)
    {
        var formation = read.Values;

        return formation.Name is null && formation.Id is null
            ? null
            : new LiveMatchFormation { Name = formation.Name, Key = formation.Id is { } id ? keys.Formations.GetValueOrDefault(id) : null };
    }

    // Which of the out-of-possession list's entries is each slot's: that phase's entries come in its own formation's slot order,
    // not each player's slot (see LineupPairing, used for the past matches' lineups too), so the entry is paired with the slot
    // by position. Slots with no position in either phase (a player who left: the game sends zero) are not paired, and keep
    // their own place. The result maps a slot to the index in the out-of-possession list.
    private static Dictionary<int, int> OutOfPossessionSlots(
        IReadOnlyList<BridgeRecordDto<BridgeLiveLineupSlotDto>> withBall, IReadOnlyList<BridgeRecordDto<BridgeLiveLineupSlotDto>> withoutBall)
    {
        static List<BridgeLineupEntryDto> Entries(IReadOnlyList<BridgeRecordDto<BridgeLiveLineupSlotDto>> items) =>
            items.Select((item, slot) => new BridgeLineupEntryDto
            {
                TeamSelectionIndex = slot,
                Position = item.Values.Position is > 0 ? item.Values.Position : null
            }).ToList();

        var paired = LineupPairing.OutOfPossessionBySlot(Entries(withBall), Entries(withoutBall));

        return paired.ToDictionary(pair => pair.Key, pair => pair.Value.TeamSelectionIndex!.Value);
    }

    private static LiveMatchRole? Role(BridgeLiveLineupSlotDto? slot, IReadOnlyDictionary<ulong, string> roles)
    {
        // The game sends zero, not nothing, for the position and role of a slot whose player left: that is nothing sent.
        return slot is null || slot.Position is null or 0 && slot.Role is null or 0
            ? null
            : new LiveMatchRole
            {
                Position = slot.Position is > 0 and var mask ? PositionMasks.ToPosition(mask) : null,
                Role = slot.Role is > 0 and var role ? roles.GetValueOrDefault(role) : null
            };
    }

    private static readonly System.Text.RegularExpressions.Regex PastEnd = new(
        @"has (\d+) items;.*must be 0 to \d+", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // The plugin's refusals that mean there is no Match to read (its screen isn't open), as opposed to any other failure.
    private static bool NoMatchRoot(GameUnavailableException exception) =>
        exception.Message.Contains("didn't send 'Match'", StringComparison.Ordinal)
        || exception.Message.Contains("no value yet", StringComparison.Ordinal)
        || exception.Message.Contains("No root binding named 'Match'", StringComparison.Ordinal);

    // The rows to go on with, by the rule the other lists follow: while the game is busy a row can come back without its
    // name, which fails the read with a message to ask again when it is idle; a few such rows are left out with a warning.
    // A list with no rows at all is an anomaly too, said in a warning (busy, it is the caller's to hear).
    private async Task<(IReadOnlyList<BridgeRecordDto<BridgeRowValues>> All, IReadOnlyList<BridgeRecordDto<BridgeRowValues>> Kept)> Checked(
        List<BridgeRecordDto<BridgeRowValues>> rows, string what, string namePath, bool expected, List<string> warnings,
        CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            if (!expected)
            {
                return (rows, rows);
            }

            if (await bridge.BusyMessageAsync(cancellationToken) is { } busy)
            {
                throw new GameUnavailableException($"The game sent no {what}. {busy}");
            }

            warnings.Add($"The game sent no {what} at all, so they are missing from the answer. Ask again in a moment.");
            return (rows, rows);
        }

        var outcome = await ListIdentity.RequireRowsAsync(
            bridge, rows, what, tolerateSome: true, row => LiveMatches.NameMissing(row, namePath), _ => null, cancellationToken);

        warnings.AddRange(ListIdentity.Warnings(outcome, what));
        return (rows, outcome.Kept);
    }

    // A list of the match's players read in one go: each item's values come back under the path asked. If the game answers
    // that list with nothing but empty rows (or refuses it), the items are read one by one instead, as the match screen
    // reads them, as many as the list really has (not a fixed squad's worth: a competition may name 7 to 9 substitutes).
    private async Task<List<BridgeRecordDto<BridgeRowValues>>> ReadRowsAsync(
        string list, string itemSuffix, string[] props, Func<string, string> asked, int defaultCount, SlowPath slow,
        CancellationToken cancellationToken)
    {
        int? count = null;

        try
        {
            var read = await bridge.GetListAsync<BridgeRowValues>(
                BridgeQuery.FromLiveMatch().List(list).Props(props.Select(asked)), cancellationToken, gapsExpected: true);

            if (read.Items.Count == 0 || read.Items.Any(row => !row.Values.IsEmpty))
            {
                return read.Items;
            }

            // Empty rows still say how many there are.
            count = Math.Max(read.Total ?? 0, read.Items.Count);
        }
        catch (GameUnavailableException)
        {
            // Falls through to the reads one by one, unless the game is busy, which is the caller's to hear.
        }

        if (await bridge.BusyMessageAsync(cancellationToken) is { } busy)
        {
            throw new GameUnavailableException(busy);
        }

        // A list the game refused is asked its size alone (no items read), before any item is read past its end.
        if (count is null)
        {
            try
            {
                var size = await bridge.GetListAsync<BridgeRowValues>(
                    BridgeQuery.FromLiveMatch().List(list).Props(props.Select(asked).Take(1)).Take(0), cancellationToken, gapsExpected: true);

                count = size.Total ?? (size.Items.Count > 0 ? size.Items.Count : null);
            }
            catch (GameUnavailableException)
            {
                // Its size isn't known either: the usual one is tried, and an item past the end is an empty row.
            }
        }

        var total = count ?? defaultCount;
        bridge.Warn($"The game gave no values for the match's '{list}' list; reading its {total} items one by one.");
        slow.Warnings.Enqueue(
            $"The game didn't answer the match's '{list}' list in one go, so its {total} items were read one by one (slower; "
            + "some may be missing if the game was slow).");

        var failedAt = new bool[total];
        var pastEnd = new bool[total];
        var token = slow.Token;

        var reads = Enumerable.Range(0, total).Select(async index =>
        {
            try
            {
                await slow.Turn.WaitAsync(token);

                try
                {
                    // Past the deadline a freed turn must not start a read: the turn is handed to a waiter before the waiter's own
                    // cancellation runs, so without this check each cancelled read would let the next one start (wasted reads that fail at once).
                    token.ThrowIfCancellationRequested();

                    return await bridge.GetRecordAsync<BridgeRowValues>(
                        BridgeQuery.FromLiveMatch().Base($"{list}[{index}]{itemSuffix}").Props(props), token);
                }
                finally
                {
                    slow.Turn.Release();
                }
            }
            catch (Exception exception) when (
                exception is GameUnavailableException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                // An item that fails (or is out of time) is an empty row, which the checks of the list treat as an anomaly.
                // Only the plugin's "has N items; ... must be 0 to N-1" says the item isn't there; time out and the rest are failures.
                if (exception is GameUnavailableException && PastEnd.IsMatch(exception.Message))
                {
                    pastEnd[index] = true;
                }
                else
                {
                    failedAt[index] = true;
                }

                return new BridgeRecordDto<BridgeRowValues>();
            }
        });

        var rows = (await Task.WhenAll(reads)).ToList();

        // With the list's size unknown, the usual one may be more than it has: the items the plugin says are out of the
        // list's range are dropped from its end (a deadline or any other failure there still counts as a failure).
        while (rows.Count > 0 && pastEnd[rows.Count - 1])
        {
            rows.RemoveAt(rows.Count - 1);
        }

        var failed = failedAt.Take(rows.Count).Count(isFailed => isFailed);

        if (failed > 0)
        {
            slow.Warnings.Enqueue($"{failed} of the {total} items of the match's '{list}' list couldn't be read one by one, so they are left empty.");
        }

        return rows;
    }

    // What the reads one by one share: a single turn-taking for all the lists, and a deadline for all of them together
    // that starts with the first and ends with the caller's own cancellation too.
    private sealed class SlowPath(CancellationToken caller, TimeSpan deadline) : IDisposable
    {
        private readonly object _lock = new();
        private CancellationTokenSource? _deadline;

        public SemaphoreSlim Turn { get; } = new(IndexedReadsAtOnce);

        public ConcurrentQueue<string> Warnings { get; } = new();

        public CancellationToken Token
        {
            get
            {
                lock (_lock)
                {
                    if (_deadline is null)
                    {
                        _deadline = CancellationTokenSource.CreateLinkedTokenSource(caller);
                        _deadline.CancelAfter(deadline);
                    }

                    return _deadline.Token;
                }
            }
        }

        public void Dispose()
        {
            Turn.Dispose();
            _deadline?.Dispose();
        }
    }
}
