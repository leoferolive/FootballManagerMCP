using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.Services;
using FootballManager.Application.Status;
using FootballManager.Domain.Status;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Tactics;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>#199: the warning for a next match without a starting eleven, in get_game_status and in the signal behind it.</summary>
public class LineupWarningTests
{
    private readonly IStatusGameClient _client = Substitute.For<IStatusGameClient>();
    private readonly ILineupGameClient _lineup = Substitute.For<ILineupGameClient>();

    private static GameReadings Running(string next, string state = "CanContinue") => new()
    {
        Plugin = new PluginStatus { Reachable = true, Version = "0.14.0" },
        Game = new GameInfo { Product = "Football Manager 27", Version = "27.2.0.2600000" },
        Save = new SaveStatus { Loaded = true, Name = "Teste" },
        Date = new DateOnly(2028, 7, 19),
        NextMatchDate = DateOnly.Parse(next),
        Team = "Ituano",
        ContinueState = state,
        LiveMatch = false,
        WriteCheck = new WriteStatus { Allowed = true }
    };

    private async Task<GameStatus> StatusAsync(GameReadings readings)
    {
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(readings);
        return await new StatusService(_client, Substitute.For<IGameIdsClient>(), KnownGameVersions.BuiltIn, _lineup).GetStatusAsync();
    }

    [Fact]
    public async Task No_lineup_the_day_before_a_match_is_a_warning_with_the_date()
    {
        _lineup.CountSelectedAsync(Arg.Any<CancellationToken>()).Returns(0);

        var status = await StatusAsync(Running("2028-07-20"));

        Assert.Contains(status.Warnings, w => w.Contains("tomorrow (2028-07-20)") && w.Contains("NO starting eleven") && w.Contains("set_tactic"));
    }

    [Fact]
    public async Task A_complete_lineup_gives_no_warning()
    {
        _lineup.CountSelectedAsync(Arg.Any<CancellationToken>()).Returns(11);

        Assert.DoesNotContain((await StatusAsync(Running("2028-07-19"))).Warnings, w => w.Contains("starting"));
    }

    [Fact]
    public async Task A_read_that_fails_or_is_unknown_gives_no_false_warning()
    {
        _lineup.CountSelectedAsync(Arg.Any<CancellationToken>()).Returns<int?>(_ => throw new GameUnavailableException("busy"));
        Assert.DoesNotContain((await StatusAsync(Running("2028-07-20"))).Warnings, w => w.Contains("starting"));

        _lineup.CountSelectedAsync(Arg.Any<CancellationToken>()).Returns((int?)null);
        Assert.DoesNotContain((await StatusAsync(Running("2028-07-20"))).Warnings, w => w.Contains("starting"));
    }

    [Fact]
    public async Task The_selection_is_not_read_when_the_match_is_far_or_the_game_busy()
    {
        _lineup.CountSelectedAsync(Arg.Any<CancellationToken>()).Returns(0);

        await StatusAsync(Running("2028-07-25"));
        await StatusAsync(Running("2028-07-20", state: "Processing"));

        await _lineup.DidNotReceive().CountSelectedAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Only_answered_places_count_and_a_missing_answer_is_unknown()
    {
        // An empty place: the player answered as null (its id then pending in the game; here left out).
        static BridgeRecordDto<BridgeLineupSlotDto> Slot(int? id) => new()
        {
            Values = new BridgeLineupSlotDto { PlayerId = id, Player = System.Text.Json.JsonDocument.Parse(id is null ? "null" : "{}").RootElement.Clone() }
        };

        Assert.Equal(0, LineupBridgeClient.Count(Enumerable.Range(0, 11).Select(_ => Slot(null)).ToList()));
        Assert.Equal(10, LineupBridgeClient.Count(Enumerable.Range(0, 11).Select(i => Slot(i == 3 ? null : 100 + i)).ToList()));
        Assert.Equal(11, LineupBridgeClient.Count(Enumerable.Range(0, 11).Select(i => Slot(100 + i)).ToList()));
        Assert.Null(LineupBridgeClient.Count(Enumerable.Range(0, 5).Select(_ => Slot(null)).ToList()));

        var pending = Enumerable.Range(0, 11).Select(_ => Slot(null)).ToList();
        pending[2].Values.Player = default;
        pending[2].Pending = [TacticConstants.LineupPlayer, TacticConstants.LineupPlayerId];
        Assert.Null(LineupBridgeClient.Count(pending));

        var errored = Enumerable.Range(0, 11).Select(_ => Slot(null)).ToList();
        errored[0].Errors = new Dictionary<string, string> { [TacticConstants.LineupPlayer] = "x", [TacticConstants.LineupPlayerId] = "x" };
        Assert.Null(LineupBridgeClient.Count(errored));
    }

    // The game never answers a property through an empty record (WriteGuard): an empty slot's id is pending while the slot's
    // player itself comes as null or the game's null reference. That is empty, not unknown.
    [Fact]
    public void An_empty_slot_is_its_player_answered_as_no_record_with_the_id_pending()
    {
        static BridgeRecordDto<BridgeLineupSlotDto> Empty(string player) => new()
        {
            Values = new BridgeLineupSlotDto { Player = System.Text.Json.JsonDocument.Parse(player).RootElement.Clone() },
            Pending = [TacticConstants.LineupPlayerId]
        };

        static BridgeRecordDto<BridgeLineupSlotDto> Filled(int id) => new()
        {
            Values = new BridgeLineupSlotDto
            {
                Player = System.Text.Json.JsonDocument.Parse("""{"$ref":"Person","index":1}""").RootElement.Clone(),
                PlayerId = id
            }
        };

        var nullPlayers = Enumerable.Range(0, 11).Select(_ => Empty("null")).ToList();
        Assert.Equal(0, LineupBridgeClient.Count(nullPlayers));

        var mixed = Enumerable.Range(0, 11).Select(i => i < 9 ? Filled(100 + i) : Empty("""{"$type":"SI.Bindable.NullReference"}""")).ToList();
        Assert.Equal(9, LineupBridgeClient.Count(mixed));

        // The player itself unanswered too: unknown.
        var bothPending = Enumerable.Range(0, 11).Select(_ => Empty("null")).ToList();
        bothPending[4].Pending = [TacticConstants.LineupPlayer, TacticConstants.LineupPlayerId];
        Assert.Null(LineupBridgeClient.Count(bothPending));

        // A player record whose id didn't come: unknown, not empty.
        var noId = Enumerable.Range(0, 11).Select(i => Filled(100 + i)).ToList();
        Assert.Equal(11, LineupBridgeClient.Count(noId));

        noId[7].Values.PlayerId = null;
        noId[7].Pending = [TacticConstants.LineupPlayerId];
        Assert.Null(LineupBridgeClient.Count(noId));
    }
}
