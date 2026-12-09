using System.Globalization;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Flow;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Status;

namespace FootballManager.Infrastructure.Clients;

// Where the game's flow stands, in a few short reads that stand apart (a game too busy to answer one leaves that value
// out, null, rather than failing the others), and the click on Continue. The state, the live-match signal and the date
// come from the plugin's /write-check, the very answer its write guard decides on; the rest from /get.
internal sealed class GameFlowBridgeClient(GameBridge bridge) : IGameFlowClient
{
    public async Task<FlowSnapshot> ReadAsync(CancellationToken cancellationToken = default)
    {
        var check = await ReadCheckAsync(cancellationToken);

        // Without a save there is nothing else to read, and the game answers nothing sensible for it.
        if (check.SaveLoaded is false)
        {
            return new FlowSnapshot { SaveLoaded = false, State = check.ContinueState };
        }

        var game = TryAsync(() => bridge.GetRecordAsync<BridgeFlowGameDto>(
            BridgeQuery.FromGame().Props([StatusConstants.GameDate, FlowConstants.GameProcessing]), cancellationToken));
        var human = TryAsync(() => bridge.GetRecordAsync<BridgeFlowHumanDto>(
            BridgeQuery.FromHuman().WithHumanAndTeam().Props(
                [FlowConstants.MustRespond, InboxConstants.UnreadCount, FlowConstants.NextFixtureDate, StatusConstants.NextFixture]),
            cancellationToken));

        await Task.WhenAll(game, human);

        var snapshot = new FlowSnapshot
        {
            SaveLoaded = true,
            State = check.ContinueState,
            RawDate = check.Date,
            // The plugin's combined signal; one that never answered IsDuringMatch can't call it "no match".
            LiveMatch = check.LiveMatch is true ? true : check.LiveMatch is false && check.DuringMatchAnswered is not false ? false : null
        };

        var gameRecord = await game;

        if (gameRecord is not null)
        {
            var pending = gameRecord.Pending ?? [];
            var errors = gameRecord.Errors ?? [];

            snapshot.Processing = pending.Contains(FlowConstants.GameProcessing) || errors.ContainsKey(FlowConstants.GameProcessing)
                ? null
                : gameRecord.Values.Processing;

            if (!pending.Contains(StatusConstants.GameDate) && ParseDay(gameRecord.Values.Date) is { } day)
            {
                snapshot.Date = day;
            }
        }

        snapshot.Date ??= ParseDay(check.Date);

        if (await human is { } humanRecord)
        {
            ReadHuman(snapshot, humanRecord);
        }

        return snapshot;
    }

    public async Task PressAsync(string? expectDate, string? expectState, CancellationToken cancellationToken = default)
    {
        // Putting the user's team back comes first and can fail: then nothing was sent, which is said as a refusal (a
        // failure after the click was sent is another thing: it may have gone through).
        try
        {
            await OwnTeam.EnsureAsync(bridge, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GameRejectedException($"The game wasn't ready to be pressed ({exception.Message}). Nothing was pressed.", exception);
        }

        // The date the click was decided on goes with it: the plugin refuses it when the game's date is another by then.
        // The plugin's own Continue rule also checks the state; a plugin without it ignores parameters it doesn't read.
        List<(string Name, string Value)> parameters = [];

        if (!string.IsNullOrEmpty(expectDate))
        {
            parameters.Add(("expectDate", expectDate));
        }

        if (!string.IsNullOrEmpty(expectState))
        {
            parameters.Add(("expectState", expectState));
        }

        try
        {
            await bridge.WriteMovingDateAsync<System.Text.Json.JsonElement>(
                BridgeQuery.Write(FlowConstants.ContinueEndpoint, parameters), cancellationToken, FlowConstants.PluginPredatesContinue);
        }
        catch (GameRejectedException exception) when (exception.Message == FlowConstants.PluginPredatesContinue)
        {
            throw new GameIncompatibleException(exception.Message);
        }
    }

    private static void ReadHuman(FlowSnapshot snapshot, BridgeRecordDto<BridgeFlowHumanDto> record)
    {
        var pending = record.Pending ?? [];
        var errors = record.Errors ?? [];

        bool Answered(string path) => !pending.Contains(path) && !errors.ContainsKey(path);

        snapshot.MustRespond = Answered(FlowConstants.MustRespond) ? record.Values.MustRespond : null;
        snapshot.Unread = Answered(InboxConstants.UnreadCount) ? record.Values.Unread : null;

        // The game answers the fixture's date when there is a next match; without one the fixture itself comes back
        // empty (null or its null reference), which is an answer of its own: no match ahead.
        if (Answered(FlowConstants.NextFixtureDate) && ParseDay(record.Values.NextFixtureDate) is { } next)
        {
            snapshot.NextMatchDate = next;
        }
        else if (Answered(StatusConstants.NextFixture) && StatusBridgeClient.NoFixture(record.Values.NextFixture))
        {
            snapshot.NoFixture = true;
        }
    }

    private async Task<BridgeWriteCheckDto> ReadCheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await bridge.GetJsonAsync<BridgeWriteCheckDto>(
                $"{StatusConstants.WriteCheckEndpoint}?timeoutMs={StatusConstants.WriteCheckTimeoutMs}", cancellationToken,
                StatusConstants.PluginPredatesWriteCheck);
        }
        catch (GameRejectedException exception)
        {
            throw new GameUnavailableException(exception.Message);
        }
    }

    // A read the game fails or can't answer leaves its values null; only losing the plugin altogether fails the snapshot
    // (the /write-check read above already threw for that).
    private static async Task<BridgeRecordDto<T>?> TryAsync<T>(Func<Task<BridgeRecordDto<T>>> read) where T : new()
    {
        try
        {
            return await read();
        }
        catch (GameUnavailableException)
        {
            return null;
        }
    }

    private static DateOnly? ParseDay(string? text)
    {
        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day)
            ? day
            : null;
    }
}
