using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Runtime.CompilerServices;
using FootballManager.Api.Responses.Matches;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.Services;
using FootballManager.Domain.Matches;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Mappings;
using Mapster;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>
/// get_live_match (#36) against the answers the plugin gave during a live match (Fixtures/LiveMatch, see its README).
/// The game here is a fake that replays them: the one-by-one reads are the captured ones; the list reads are synthesised
/// from the same values.
/// </summary>
public class LiveMatchTests
{
    static LiveMatchTests()
    {
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
    }

    // ---- the client

    [Fact]
    public async Task A_match_in_progress_is_read_in_six_gets_with_no_indexed_reads()
    {
        var game = new LiveGame("minute-55");

        var match = await Client(game).GetLiveMatchAsync();

        // Whether a match is on, the match, the three lists, and the match players again with the Tactic as reference (#143).
        Assert.Equal(6, MatchPaths(game).Count);

        // And the tactic in use, which is its own reads: the game's names, the tactic as a whole, the shape and lineup of
        // each phase, the team instructions, and the names of the options the game lists none for.
        Assert.Equal(9, game.Paths.Count - MatchPaths(game).Count);
        Assert.DoesNotContain(MatchPaths(game), path => path.Contains("base=")
            && !path.Contains("props=IsDuringMatch"));
        Assert.True(match.InMatch);
        Assert.Null(match.Message);
        Assert.Empty(match.Warnings);
    }

    [Fact]
    public async Task The_tactic_in_use_in_the_match_is_read_from_the_matchs_own_tactic()
    {
        var game = new LiveGame("minute-55");
        var match = await Client(game).GetLiveMatchAsync();
        var tactic = match.Tactic!;

        Assert.Empty(match.Warnings);
        Assert.Equal("Cautious", tactic.Mentality);
        Assert.Equal("Cautelosa", tactic.MentalityName);
        Assert.Equal(5, tactic.SubstitutionsRemaining);
        Assert.Equal(3, tactic.StoppagesRemaining);
        Assert.Equal("4-1-2-3 MD Com Extremos", tactic.FormationInPossession!.Name);
        Assert.Equal("4-4-2 Losango Sem Extremos", tactic.FormationOutOfPossession!.Name);
        Assert.NotNull(tactic.FormationInPossession.Key);

        // The eleven, in slot order, each with a position and role in both phases (they differ between the phases).
        Assert.Equal(11, tactic.Lineup.Count);
        Assert.Equal("Tadeu", tactic.Lineup[0].Player);
        Assert.Equal("GK", tactic.Lineup[0].InPossession!.Position!.Code);
        Assert.All(tactic.Lineup, slot => Assert.NotNull(slot.OutOfPossession?.Position));
        Assert.Contains(tactic.Lineup, slot => slot.InPossession!.Position != slot.OutOfPossession!.Position);
        Assert.Equal("AttackTransitionCounter", tactic.TeamInstructions["AttackingTransition"]);
        Assert.Contains("TeamWidth", tactic.TeamInstructions.Keys);

        // Read from the match's tactic with the user's contexts, never from the saved one.
        Assert.All(game.Paths.Where(path => path.Contains("base=Tactic")), path => Assert.Contains("contexts=true", path));
        Assert.DoesNotContain(game.Paths, path => path.Contains("Team.Tactic"));
    }

    [Fact]
    public async Task A_tactic_the_game_does_not_answer_is_a_warning_and_the_rest_of_the_match_is_given()
    {
        var match = await Client(new LiveGame("minute-55", tacticRefused: true)).GetLiveMatchAsync();

        Assert.Null(match.Tactic);
        Assert.Equal(2, match.HomeGoals);
        Assert.Contains(match.Warnings, warning => warning.StartsWith("The tactic in use in the match couldn't be read"));
    }

    [Fact]
    public async Task Without_the_instruction_catalog_the_rest_of_the_tactic_is_kept_and_the_instructions_are_a_warning()
    {
        var match = await Client(new LiveGame("minute-55", instructionCatalogRefused: true)).GetLiveMatchAsync();
        var tactic = match.Tactic!;

        Assert.Equal("Cautious", tactic.Mentality);
        Assert.Equal(5, tactic.SubstitutionsRemaining);
        Assert.Equal("4-1-2-3 MD Com Extremos", tactic.FormationInPossession!.Name);
        Assert.Equal(11, tactic.Lineup.Count);
        Assert.Empty(tactic.TeamInstructions);
        Assert.Contains(match.Warnings, warning => warning.StartsWith("The team instructions in use in the match couldn't be read"));
        Assert.DoesNotContain(match.Warnings, warning => warning.StartsWith("The tactic in use in the match couldn't be read"));
    }

    [Fact]
    public async Task A_light_poll_without_players_does_not_read_the_tactic()
    {
        var game = new LiveGame("minute-55");
        var match = await Client(game).GetLiveMatchAsync(includePlayers: false);

        Assert.Null(match.Tactic);
        Assert.DoesNotContain(game.Paths, path => path.Contains("base=Tactic"));
    }

    [Fact]
    public void The_response_carries_the_tactic_and_no_longer_lists_it_as_unavailable()
    {
        var domain = new LiveMatchBuilder().Match();
        domain.Tactic = new LiveMatchTactic
        {
            Mentality = "Cautious",
            SubstitutionsRemaining = 5,
            Lineup = [new LiveMatchLineupSlot { Slot = 0, Player = "Lauro", InPossession = new LiveMatchRole { Position = PositionMasks.ToPosition(1), Role = "Keeper" } }]
        };

        var response = domain.Adapt<LiveMatchResponse>();

        Assert.Equal("Cautious", response.Tactic!.Mentality);
        Assert.Equal("GK", response.Tactic.Lineup![0].InPossession!.Position);
        Assert.DoesNotContain(response.Unavailable!, line => line.StartsWith("substitutions and stoppages"));
    }

    [Fact]
    public async Task The_score_clock_period_and_context_are_those_of_the_match_screen()
    {
        var match = await Client(new LiveGame("minute-55")).GetLiveMatchAsync();

        // The Match's MatchHomeScore/MatchAwayScore, not the fixture's stale text.
        Assert.Equal(2, match.HomeGoals);
        Assert.Equal(2, match.AwayGoals);
        Assert.Equal("SecondHalf", match.Period);
        Assert.Equal("55:26", match.Clock);
        Assert.Equal(55, match.Minute);
        Assert.Null(match.AddedTimeMinutes);
        Assert.Equal(Venue.Home, match.HumanSide);
        Assert.Equal("Real Vilanova", match.Home!.Name);
        Assert.True(match.Home.IsHuman);
        Assert.Equal("Atlético Serrano", match.Away!.Name);
        Assert.False(match.Away.IsHuman);
        Assert.Equal("Atlético Serrano", match.Opponent);
        Assert.Equal("Liga Nacional Série B", match.Competition);
        Assert.Equal("Estádio Municipal Aurora", match.Stadium);
        Assert.Equal("20:30", match.Kickoff);
        Assert.Equal("3º", match.Home.LeaguePosition);
        Assert.Equal("10°C, Calmo", match.Weather);
    }

    [Fact]
    public async Task Players_are_on_the_pitch_on_the_bench_or_gone_with_the_minutes_they_came_and_went()
    {
        var match = await Client(new LiveGame("minute-55")).GetLiveMatchAsync();
        var away = match.Away!.Players;

        Assert.Equal(11, away.Count(player => player.Status == LivePlayerStatus.OnPitch));
        Assert.Equal(2, away.Count(player => player.Status == LivePlayerStatus.SubbedOff));
        Assert.Equal(10, away.Count(player => player.Status == LivePlayerStatus.Bench));
        Assert.Equal(11, match.Home!.Players.Count(player => player.Status == LivePlayerStatus.OnPitch));
        Assert.Equal(12, match.Home.Players.Count(player => player.Status == LivePlayerStatus.Bench));

        // On the pitch first, goalkeeper first, then the bench, then those who left.
        Assert.Equal(
            [LivePlayerStatus.OnPitch, LivePlayerStatus.Bench, LivePlayerStatus.SubbedOff],
            away.Select(player => player.Status).Distinct());
        Assert.Equal("Cleber", away[0].Name);
        Assert.Equal("GK", away[0].Position!.Code);

        // A substitute on since 49' is no longer a "sub" to the game, and holds the slot of the one who left.
        var on = away.Single(player => player.Name == "Nando Berto");
        Assert.Equal(LivePlayerStatus.OnPitch, on.Status);
        Assert.Equal(49, on.MinuteOn);
        Assert.Null(on.MinuteOff);
        Assert.Equal("AMR", on.Position!.Code);

        var off = away.Single(player => player.Name == "Juninho");
        Assert.Equal(LivePlayerStatus.SubbedOff, off.Status);
        Assert.Equal(49, off.MinuteOff);
        Assert.Equal(1, off.Goals);
        Assert.Equal(1, off.Assists);
        Assert.NotNull(off.Stats);

        // The bench has no numbers to show, and no position.
        var bench = away.First(player => player.Status == LivePlayerStatus.Bench);
        Assert.Null(bench.Stats);
        Assert.Null(bench.Position);
        Assert.Null(bench.Rating);
    }

    [Fact]
    public async Task A_player_who_left_keeps_his_position_and_one_without_it_never_seen_is_marked_uncertain_not_guessed()
    {
        var kept = await Client(new LiveGame("minute-55")).GetLiveMatchAsync();
        Assert.Equal("AMR", kept.Away!.Players.Single(player => player.Name == "Juninho").Position!.Code);
        Assert.Null(kept.Away.Players.Single(player => player.Name == "Juninho").PositionFrom);
        Assert.DoesNotContain(kept.Warnings, warning => warning.Contains("Position not sent"));

        // #142: a leaver whose numbers row has no position (the user's side). Nando Berto came on at his minute, in his slot, but the
        // slot's position now isn't taken for his (#143: the shape may have changed with the change).
        var data = Harvest("minute-55");
        data["AwayStats"]!.AsArray().Single(row => row!["Player.Name"]!.GetValue<string>() == "Juninho")!["Position"] = 0;

        var match = await Client(new LiveGame("minute-55", data: data)).GetLiveMatchAsync();
        var off = match.Away!.Players.Single(player => player.Name == "Juninho");

        Assert.Null(off.Position);
        Assert.Equal(PositionSources.Uncertain, off.PositionFrom);
        Assert.Contains(match.Warnings, warning => warning.Contains("Position not sent by the game for Juninho"));
        Assert.NotNull(off.Stats);
    }

    // #142: a simple change on the user's side (zeroed mask), two in the same minute, and the AI side keeping its mask.
    private const int Dc = 16, Mr = 256, Amr = 2048, St = 16384;

    // Player i of a side goes off at a minute and player j comes on in his slot with a mask; the leaver's mask is zeroed
    // (the user's side) or kept (the AI's), and his index is -1 either way.
    private static void Change(JsonObject data, string side, int off, int on, int minute, int onMask, bool zeroed)
    {
        var rows = data[side == "H" ? "HomeStats" : "AwayStats"]!.AsArray();
        var players = data["matchplayers"]!.AsArray();
        var offset = side == "H" ? 0 : rows.Count;
        var leaver = rows[off]!.AsObject();
        var entrant = rows[on]!.AsObject();

        entrant["PlayerTeamSelectionIndex"] = leaver["PlayerTeamSelectionIndex"]!.GetValue<int>();
        entrant["Position"] = onMask;
        leaver["PlayerTeamSelectionIndex"] = -1;

        if (zeroed)
        {
            leaver["Position"] = 0;
        }

        players[offset + off]!["CameOffMinute"] = minute;
        players[offset + on]!["CameOnMinute"] = minute;
        players[offset + on]!["IsSub"] = false;
    }

    private static JsonObject UserSide()
    {
        var data = Synthetic(23, 23);

        foreach (var row in data["HomeStats"]!.AsArray().Concat(data["AwayStats"]!.AsArray()))
        {
            row!["Position"] = Dc;
        }

        return data;
    }

    private static LiveMatchPlayer Of(LiveMatch match, string name) =>
        match.Home!.Players.Concat(match.Away!.Players).Single(player => player.Name == name);

    // ---- #143: the last position seen on the pitch (the game keeps no history and zeroes a leaver's position)

    private static JsonObject UserSideAt(string clock, params (int Index, int Mask)[] masks)
    {
        var data = UserSide();
        data["match"]!["MatchTime"] = clock;

        foreach (var (index, mask) in masks)
        {
            data["HomeStats"]!.AsArray()[index]!["Position"] = mask;
        }

        return data;
    }

    [Fact]
    public async Task A_player_who_left_gets_the_position_he_was_last_seen_in_and_the_minute_he_was_seen()
    {
        var memory = new LiveMatchPositionMemory();

        await Client(new LiveGame("", data: UserSideAt("62:10", (4, Mr))), memory: memory).GetLiveMatchAsync();

        // He leaves; the game zeroes his mask and the substitute's too (as t17/t23 show).
        var after = UserSideAt("66:00");
        Change(after, "H", off: 4, on: 14, minute: 66, onMask: 0, zeroed: true);
        var match = await Client(new LiveGame("", data: after), memory: memory).GetLiveMatchAsync();
        var off = Of(match, "Fulano H4");

        Assert.Equal("MR", off.Position!.Code);
        Assert.Equal("lastSeen", off.PositionFrom);
        Assert.Equal(62, off.PositionSeenMinute);
        Assert.DoesNotContain(match.Warnings, warning => warning.Contains("Position not sent"));
        Assert.Contains("\"positionFrom\":\"lastSeen\"", Json(match));
    }

    [Fact]
    public async Task After_a_change_of_shape_the_last_seen_position_is_given_and_not_the_one_the_slot_has_now()
    {
        // Matheusinho / Andre Anderson (t14-t17, 2026-12-14): the slot's position after the change is not the leaver's.
        var memory = new LiveMatchPositionMemory();

        await Client(new LiveGame("", data: UserSideAt("60:00", (4, Mr))), memory: memory).GetLiveMatchAsync();
        await Client(new LiveGame("", data: UserSideAt("64:00", (4, Amr))), memory: memory).GetLiveMatchAsync();

        var after = UserSideAt("66:00");
        Change(after, "H", off: 4, on: 14, minute: 66, onMask: St, zeroed: true);
        var match = await Client(new LiveGame("", data: after), memory: memory).GetLiveMatchAsync();
        var off = Of(match, "Fulano H4");

        Assert.Equal("AMR", off.Position!.Code);
        Assert.Equal("lastSeen", off.PositionFrom);
        Assert.Equal(64, off.PositionSeenMinute);
        Assert.Equal("ST", Of(match, "Fulano H14").Position!.Code);
    }

    [Fact]
    public async Task Two_players_with_the_same_name_and_squad_number_are_not_given_a_last_seen_position()
    {
        var memory = new LiveMatchPositionMemory();
        var before = UserSideAt("62:00", (4, Mr));
        var after = UserSideAt("66:00");
        Change(after, "H", off: 4, on: 14, minute: 66, onMask: 0, zeroed: true);

        foreach (var data in new[] { before, after })
        {
            // A bench player with the leaver's name and number (the game sent no numbers: both 0).
            data["matchplayers"]![15]!["Person.Name"] = "Fulano H4";
            data["matchplayers"]![15]!["SquadNumber"] = data["matchplayers"]![4]!["SquadNumber"]!.DeepClone();
        }

        await Client(new LiveGame("", data: before), memory: memory).GetLiveMatchAsync();
        var match = await Client(new LiveGame("", data: after), memory: memory).GetLiveMatchAsync();
        var off = match.Home!.Players.Single(player => player.Status == LivePlayerStatus.SubbedOff);

        Assert.Null(off.Position);
        Assert.Equal("uncertain", off.PositionFrom);
    }

    [Fact]
    public async Task A_player_never_seen_on_the_pitch_stays_uncertain()
    {
        var data = UserSideAt("66:00");
        Change(data, "H", off: 4, on: 14, minute: 66, onMask: 0, zeroed: true);
        Change(data, "H", off: 5, on: 15, minute: 66, onMask: 0, zeroed: true);

        // A fresh memory (the server started after the change): nothing seen, so nothing is guessed.
        var match = await Client(new LiveGame("", data: data), memory: new LiveMatchPositionMemory()).GetLiveMatchAsync();

        foreach (var name in new[] { "Fulano H4", "Fulano H5" })
        {
            Assert.Null(Of(match, name).Position);
            Assert.Equal("uncertain", Of(match, name).PositionFrom);
            Assert.Null(Of(match, name).PositionSeenMinute);
        }

        Assert.Contains(match.Warnings, warning => warning.Contains("Position not sent by the game for Fulano H4, Fulano H5"));
    }

    [Fact]
    public async Task The_memory_is_emptied_by_another_match_and_when_no_match_is_in_progress()
    {
        var memory = new LiveMatchPositionMemory();
        var before = UserSideAt("62:00", (4, Mr));
        var after = UserSideAt("66:00");
        Change(after, "H", off: 4, on: 14, minute: 66, onMask: 0, zeroed: true);
        Change(after, "H", off: 5, on: 15, minute: 66, onMask: 0, zeroed: true);

        await Client(new LiveGame("", data: before), memory: memory).GetLiveMatchAsync();

        // Another match (other kick-off): what was seen in the first one is not his.
        after["match"]!["KickoffTime"] = "other";
        var another = await Client(new LiveGame("", data: after), memory: memory).GetLiveMatchAsync();
        Assert.Equal("uncertain", Of(another, "Fulano H4").PositionFrom);

        // No match in progress: Clear() forgets what was seen.
        var key = LiveMatchPositionMemory.KeyOf("a", "b", "k", "c");
        memory.Record(key, new LiveMatch
        {
            InMatch = true,
            HumanSide = Venue.Home,
            Minute = 5,
            Home = new LiveMatchTeam { Name = "T", Stats = new LiveMatchStats(), Players = [new LiveMatchPlayer { Name = "X", SquadNumber = 9, Status = LivePlayerStatus.OnPitch, Position = PositionMasks.ToPosition(Mr) }] }
        });
        Assert.Single(memory.Snapshot(key, 6));
        memory.Clear();
        Assert.Empty(memory.Snapshot(key, 6));
    }

    [Fact]
    public void The_memory_keeps_one_match_and_resets_when_the_clock_runs_far_back()
    {
        var memory = new LiveMatchPositionMemory();
        var team = new LiveMatchTeam { Name = "T", Stats = new LiveMatchStats(), Players = [new LiveMatchPlayer { Name = "X", SquadNumber = 9, Status = LivePlayerStatus.OnPitch, Position = PositionMasks.ToPosition(Mr) }] };

        memory.Record("m1", new LiveMatch { InMatch = true, HumanSide = Venue.Home, Minute = 70, Home = team });
        Assert.Single(memory.Snapshot("m1", 71));
        Assert.Single(memory.Snapshot("m1", 65));
        Assert.Empty(memory.Snapshot("m1", 5));
        memory.Record("m1", new LiveMatch { InMatch = true, HumanSide = Venue.Home, Minute = 10, Home = team });
        Assert.Empty(memory.Snapshot("m2", 10));
        Assert.Empty(memory.Snapshot("m1", 10));
    }

    [Fact]
    public async Task A_simple_change_on_the_user_side_never_seen_is_not_given_the_position_of_the_slot_of_the_substitute()
    {
        var data = UserSide();
        Change(data, "H", off: 4, on: 14, minute: 63, onMask: Mr, zeroed: true);

        var match = await Client(new LiveGame("", data: data)).GetLiveMatchAsync();
        var off = Of(match, "Fulano H4");

        Assert.Equal(LivePlayerStatus.SubbedOff, off.Status);
        Assert.Null(off.Position);
        Assert.Equal("uncertain", off.PositionFrom);
        Assert.Contains(match.Warnings, warning => warning.Contains("Position not sent by the game for Fulano H4"));
        Assert.Equal("MR", Of(match, "Fulano H14").Position!.Code);
        Assert.Null(Of(match, "Fulano H14").PositionFrom);
        Assert.Contains("\"positionFrom\":\"uncertain\"", Json(match));
    }

    [Fact]
    public async Task Two_changes_in_the_same_minute_cannot_be_told_apart_so_nothing_is_guessed_and_it_is_marked_uncertain()
    {
        var data = UserSide();
        Change(data, "H", off: 4, on: 14, minute: 70, onMask: Mr, zeroed: true);
        Change(data, "H", off: 5, on: 15, minute: 70, onMask: St, zeroed: true);

        var match = await Client(new LiveGame("", data: data)).GetLiveMatchAsync();

        foreach (var name in new[] { "Fulano H4", "Fulano H5" })
        {
            Assert.Null(Of(match, name).Position);
            Assert.Equal("uncertain", Of(match, name).PositionFrom);
        }

        Assert.Contains(match.Warnings, warning => warning.Contains("Position not sent by the game for Fulano H4, Fulano H5"));
    }

    [Fact]
    public async Task Changes_in_different_minutes_never_seen_are_each_uncertain()
    {
        var data = UserSide();
        Change(data, "H", off: 4, on: 14, minute: 60, onMask: Mr, zeroed: true);
        Change(data, "H", off: 5, on: 15, minute: 75, onMask: St, zeroed: true);
        Change(data, "H", off: 14, on: 16, minute: 80, onMask: Amr, zeroed: true);

        var match = await Client(new LiveGame("", data: data)).GetLiveMatchAsync();

        // No read saw them on the pitch: none is given the position his slot has now.
        foreach (var name in new[] { "Fulano H4", "Fulano H5", "Fulano H14" })
        {
            Assert.Null(Of(match, name).Position);
            Assert.Equal("uncertain", Of(match, name).PositionFrom);
        }
    }

    [Fact]
    public async Task The_ai_side_keeps_the_mask_of_a_player_who_left_and_it_is_not_deduced()
    {
        var data = UserSide();
        Change(data, "A", off: 4, on: 14, minute: 51, onMask: Mr, zeroed: false);

        var match = await Client(new LiveGame("", data: data)).GetLiveMatchAsync();
        var off = Of(match, "Fulano A4");

        Assert.Equal("DC", off.Position!.Code);
        Assert.Null(off.PositionFrom);
        Assert.DoesNotContain(match.Warnings, warning => warning.Contains("Position not sent"));
    }

    [Fact]
    public async Task Cards_goals_and_the_central_slots_side_come_from_the_players()
    {
        var match = await Client(new LiveGame("minute-55")).GetLiveMatchAsync();

        Assert.Equal(2, match.Away!.YellowCards);
        Assert.Equal(0, match.Away.RedCards);
        Assert.Equal(0, match.Home!.YellowCards);
        Assert.True(match.Away.Players.Single(player => player.Name == "Pedrinho").YellowCard);

        var scorer = match.Home.Players.Single(player => player.Name == "Gilsinho");
        Assert.Equal(2, scorer.Goals);
        Assert.Equal(7.85, Math.Round(scorer.Rating!.Value, 2));

        // Position masks: 2097168 is DC with the right-of-centre bit; 4 is DR.
        Assert.Equal("DCR", match.Away.Players.Single(player => player.Name == "Mauri").Position!.Code);
        Assert.Equal("DR", match.Home.Players.Single(player => player.Name == "Ravel").Position!.Code);
    }

    [Fact]
    public async Task A_teams_numbers_are_the_sums_of_its_players_including_those_who_left()
    {
        var match = await Client(new LiveGame("minute-55")).GetLiveMatchAsync();
        var data = Harvest("minute-55");

        foreach (var (team, stats) in new[] { (match.Home!, "HomeStats"), (match.Away!, "AwayStats") })
        {
            var rows = data[stats]!.AsArray();

            Assert.Equal(rows.Sum(row => row!["TotalShots"]!.GetValue<int>()), team.Stats.Shots);
            Assert.Equal(rows.Sum(row => row!["ShotsOnTarget"]!.GetValue<int>()), team.Stats.ShotsOnTarget);
            Assert.Equal(rows.Sum(row => row!["PassAttempts"]!.GetValue<int>()), team.Stats.PassesAttempted);
            Assert.Equal(rows.Sum(row => row!["PassCompleted"]!.GetValue<int>()), team.Stats.PassesCompleted);
            Assert.Equal(rows.Sum(row => row!["FoulsMade"]!.GetValue<int>()), team.Stats.FoulsCommitted);
            Assert.Equal(rows.Sum(row => row!["ExpectedGoals"]!.GetValue<double>()), team.Stats.ExpectedGoals, 3);
        }

        // What the discovery read at minute 55: the home side's 5 shots (4 on target), 342 passes (299 completed) and
        // 3 fouls; the away side's 6 shots, 312 passes and 7 fouls.
        Assert.Equal(5, match.Home!.Stats.Shots);
        Assert.Equal(4, match.Home.Stats.ShotsOnTarget);
        Assert.Equal(342, match.Home.Stats.PassesAttempted);
        Assert.Equal(299, match.Home.Stats.PassesCompleted);
        Assert.Equal(87, match.Home.Stats.PassCompletionPercent);
        Assert.Equal(3, match.Home.Stats.FoulsCommitted);
        Assert.Equal(6, match.Away!.Stats.Shots);
        Assert.Equal(312, match.Away.Stats.PassesAttempted);
        Assert.Equal(7, match.Away.Stats.FoulsCommitted);
    }

    [Fact]
    public async Task Reading_the_items_one_by_one_gives_the_same_match_when_the_game_answers_the_lists_with_nothing()
    {
        var lists = new LiveGame("minute-55");
        var oneByOne = new LiveGame("minute-55", listsAnswer: ListsAnswer.EmptyRows);

        var expected = await Client(lists).GetLiveMatchAsync();
        var actual = await Client(oneByOne).GetLiveMatchAsync();

        // The same match, but for the warning that the lists were read one by one.
        Assert.Contains(actual.Warnings, warning => warning.Contains("one by one"));
        actual.Warnings = [];
        Assert.Equal(Json(expected), Json(actual));

        // 46 match players and 2 x 23 numbers, each its own GET, after the game's flag, the match and the three lists; the
        // game was asked once whether it was busy before the many reads.
        Assert.Equal(46 + 23 + 23, oneByOne.Paths.Count(path => path.Contains("base=Match")));
        Assert.Equal(1, oneByOne.ContinueReads);
        Assert.Equal(6 + 92 + 1, MatchPaths(oneByOne).Count);
        Assert.Contains(oneByOne.Paths, path => Uri.UnescapeDataString(path).Contains("base=MatchPlayers[45].player"));
        Assert.Contains(oneByOne.Paths, path => Uri.UnescapeDataString(path).Contains("base=MatchAwayTeamPlayers[22]&"));
    }

    [Fact]
    public async Task Reading_one_by_one_also_happens_when_the_game_refuses_the_lists()
    {
        var game = new LiveGame("minute-55", listsAnswer: ListsAnswer.Refuse);

        var match = await Client(game).GetLiveMatchAsync();

        Assert.Equal("Gilsinho", Assert.Single(match.Home!.Players, player => player.Goals > 0).Name);
        Assert.Contains(game.Paths, path => path.Contains("base=MatchPlayers"));
    }

    [Fact]
    public async Task The_first_half_and_half_time_are_read_the_same_way()
    {
        var first = await Client(new LiveGame("minute-25")).GetLiveMatchAsync();
        var half = await Client(new LiveGame("half-time")).GetLiveMatchAsync();

        Assert.Equal(("FirstHalf", 25, 0, 1), (first.Period, first.Minute, first.HomeGoals, first.AwayGoals));
        Assert.Equal(("HalfTime", 45, 0, 2), (half.Period, half.Minute, half.HomeGoals, half.AwayGoals));

        // Nobody has come on yet: eleven and the full bench each.
        Assert.All(new[] { first.Home!, first.Away!, half.Home!, half.Away! }, team =>
        {
            Assert.Equal(11, team.Players.Count(player => player.Status == LivePlayerStatus.OnPitch));
            Assert.Equal(12, team.Players.Count(player => player.Status == LivePlayerStatus.Bench));
        });
    }

    [Fact]
    public async Task With_no_match_in_progress_the_answer_says_so_after_one_read()
    {
        var game = new LiveGame("minute-55", duringMatch: false);

        var match = await Client(game).GetLiveMatchAsync();

        Assert.False(match.InMatch);
        Assert.Contains("No match is in progress", match.Message);
        Assert.Null(match.Home);
        Assert.Single(game.Paths);
        Assert.Equal(0, game.ContinueReads);
    }

    [Fact]
    public async Task A_match_without_its_screen_answers_like_none_when_the_game_is_not_busy()
    {
        var game = new LiveGame("minute-55", matchStatus: HttpStatusCode.InternalServerError, continueState: "CanContinue");

        var match = await Client(game).GetLiveMatchAsync();

        Assert.False(match.InMatch);
        Assert.Contains("match screen isn't open", match.Message);
    }

    [Fact]
    public async Task A_match_read_that_fails_while_the_game_processes_is_busy_not_no_match()
    {
        var game = new LiveGame("minute-55", matchStatus: HttpStatusCode.InternalServerError, continueState: "Processing");

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(game).GetLiveMatchAsync());

        Assert.Contains("busy (Processing)", exception.Message);
    }

    [Fact]
    public async Task A_flag_the_game_did_not_answer_is_busy_or_the_match_is_tried_anyway()
    {
        var busy = new LiveGame("minute-55", duringMatch: null, continueState: "Processing");
        var idle = new LiveGame("minute-55", duringMatch: null, continueState: "CanContinue");

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(busy).GetLiveMatchAsync());
        var match = await Client(idle).GetLiveMatchAsync();

        Assert.Contains("busy (Processing)", exception.Message);
        Assert.True(match.InMatch);
        Assert.Equal(55, match.Minute);
    }

    [Fact]
    public async Task A_flag_the_game_did_not_answer_and_no_match_screen_is_no_match_with_a_clear_message_not_an_error()
    {
        var game = new LiveGame("minute-55", duringMatch: null, matchStatus: HttpStatusCode.InternalServerError);

        var match = await Client(game).GetLiveMatchAsync();

        Assert.False(match.InMatch);
        Assert.Contains("didn't say whether a match is in progress", match.Message);
    }

    [Fact]
    public async Task A_flag_read_the_game_fails_while_idle_still_tries_the_match()
    {
        var game = new LiveGame("minute-55", flagStatus: HttpStatusCode.InternalServerError);

        var match = await Client(game).GetLiveMatchAsync();

        Assert.True(match.InMatch);
    }

    [Fact]
    public async Task A_match_read_that_fails_for_another_reason_keeps_its_reason_and_is_not_no_screen()
    {
        var game = new LiveGame("minute-55", matchStatus: HttpStatusCode.InternalServerError, matchError: "Out of memory in the plugin.");

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(game).GetLiveMatchAsync());

        Assert.Contains("Out of memory in the plugin.", exception.Message);
    }

    [Fact]
    public async Task A_match_with_no_value_yet_is_a_match_without_its_screen()
    {
        var game = new LiveGame("minute-55", matchStatus: HttpStatusCode.InternalServerError, matchError: "The source record has no value yet.");

        var match = await Client(game).GetLiveMatchAsync();

        Assert.False(match.InMatch);
        Assert.Contains("match screen isn't open", match.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_plugins_own_missing_Match_root_error_is_no_match_not_an_error(bool flagAnswered)
    {
        var game = new LiveGame(
            "minute-55", duringMatch: flagAnswered ? true : null, matchStatus: HttpStatusCode.BadRequest,
            matchError: "No root binding named 'Match'. See /bindings for the available ones.");

        var match = await Client(game).GetLiveMatchAsync();

        Assert.False(match.InMatch);
    }

    [Fact]
    public async Task Players_without_names_while_the_game_processes_fail_as_busy_and_a_healthy_read_never_asks()
    {
        var healthy = new LiveGame("minute-55", continueState: "Processing");
        await Client(healthy).GetLiveMatchAsync();
        Assert.Equal(0, healthy.ContinueReads);

        var nameless = new LiveGame("minute-55", continueState: "Processing", listsAnswer: ListsAnswer.NamelessPlayers);
        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(nameless).GetLiveMatchAsync());

        Assert.Contains("busy (Processing)", exception.Message);
        Assert.Contains("match players without a name", exception.Message);
    }

    [Fact]
    public async Task A_few_nameless_players_while_the_game_is_idle_are_left_out_with_a_warning()
    {
        var game = new LiveGame("minute-55", listsAnswer: ListsAnswer.OneNamelessPlayer);

        var match = await Client(game).GetLiveMatchAsync();

        Assert.Equal(22, match.Home!.Players.Count);
        Assert.Equal(23, match.Away!.Players.Count);
        Assert.Contains("1 match players(s) without a name", Assert.Single(match.Warnings));
    }

    [Fact]
    public async Task The_service_turns_an_unreachable_game_into_a_game_unavailable_error_and_a_light_poll_drops_the_players()
    {
        var failing = Substitute.For<ILiveMatchGameClient>();
        failing.GetLiveMatchAsync(true, default).ReturnsForAnyArgs<Task<LiveMatch>>(_ => throw new GameUnavailableException("The game is busy (Processing)."));

        var error = await new LiveMatchService(failing).GetLiveMatchAsync();
        Assert.True(error.HasError<FootballManager.Application.ResultErrors.GameUnavailableError>());

        var game = Substitute.For<ILiveMatchGameClient>();
        game.GetLiveMatchAsync(true, default).ReturnsForAnyArgs(_ => Task.FromResult(new LiveMatchBuilder().Match()));

        var light = (await new LiveMatchService(game).GetLiveMatchAsync(includePlayers: false)).Value;
        Assert.Empty(light.Home!.Players);
        Assert.Empty(light.Away!.Players);
        Assert.Equal(7, light.Home.Stats.Shots);
    }

    [Theory]
    [InlineData("55:26", 55)]
    [InlineData("00:03", 0)]
    [InlineData("90:00", 90)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("soon", null)]
    public void The_minute_is_the_clocks_whole_minutes(string? clock, int? minute)
    {
        Assert.Equal(minute, LiveMatches.Minute(clock));
    }

    // ---- the answer

    [Fact]
    public async Task The_response_says_what_it_is_not_and_leaves_out_what_is_zero()
    {
        var match = await Client(new LiveGame("minute-55")).GetLiveMatchAsync();

        var response = match.Adapt<LiveMatchResponse>();

        Assert.Equal(new LiveScoreResponse { Home = 2, Away = 2 }.Home, response.Score!.Home);
        Assert.Equal("Home", response.HumanSide);
        Assert.Contains("possession isn't available", response.StatsNote);
        Assert.Contains(response.Unavailable!, line => line.StartsWith("possession"));
        Assert.Contains(response.Unavailable!, line => line.StartsWith("the events timeline"));
        Assert.Contains(response.Unavailable!, line => line.StartsWith("the minute of a goal or a card"));
        var scorer = response.Home!.Players!.Single(player => player.Name == "Gilsinho");
        Assert.Equal(2, scorer.Goals);
        Assert.Equal(7.85, scorer.Rating);

        // A player with nothing to report carries no flags or zero counts.
        var quiet = response.Home.Players![0];
        Assert.Null(quiet.Goals);
        Assert.Null(quiet.Assists);
        Assert.Null(quiet.YellowCard);
        Assert.Null(quiet.RedCard);
        Assert.Null(quiet.MinuteOn);
        Assert.Equal("OnPitch", quiet.Status);

        // Numbers are rounded to two decimals.
        Assert.Equal(Math.Round(response.Home.Stats.ExpectedGoals, 2), response.Home.Stats.ExpectedGoals);
        Assert.Equal(Math.Round(response.Away!.Stats.DistanceKm, 2), response.Away.Stats.DistanceKm);
    }

    [Fact]
    public async Task With_no_match_the_response_has_only_in_match_and_the_message()
    {
        var match = await Client(new LiveGame("minute-55", duringMatch: false)).GetLiveMatchAsync();

        var json = JsonSerializer.SerializeToNode(match.Adapt<LiveMatchResponse>(), ApiOptions)!.AsObject();

        Assert.Equal(["inMatch", "message"], json.Select(pair => pair.Key).Order());
        Assert.False(json["inMatch"]!.GetValue<bool>());
    }

    [Fact]
    public async Task The_players_are_left_out_of_the_response_when_the_service_cleared_them()
    {
        var match = new LiveMatchBuilder().Match();
        match.Home!.Players.Clear();

        var response = match.Adapt<LiveMatchResponse>();

        Assert.Null(response.Home!.Players);
        Assert.NotNull(response.Away!.Players);
    }

    [Fact]
    public async Task The_tool_asks_the_endpoint_for_the_light_poll_or_the_whole_match()
    {
        var handler = new RecordingHandler("{}");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("FootballManagerApi").Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5120") });

        await McpServer.Tools.LiveMatchTools.GetLiveMatch(factory);
        await McpServer.Tools.LiveMatchTools.GetLiveMatch(factory, includePlayers: false);

        Assert.Equal(
            ["/api/v1/match/live?includePlayers=true", "/api/v1/match/live?includePlayers=false"],
            handler.Requests.Select(request => request.Uri!.PathAndQuery));
    }

    // ---- squads of other sizes, matching, the slow path

    [Fact]
    public async Task A_competition_with_fewer_substitutes_is_split_by_the_real_sizes_whether_the_lists_answer_or_not()
    {
        foreach (var answer in new[] { ListsAnswer.Items, ListsAnswer.EmptyRows, ListsAnswer.RefuseButSizes })
        {
            var game = new LiveGame("", listsAnswer: answer, data: Synthetic(20, 20));

            var match = await Client(game).GetLiveMatchAsync();

            Assert.Equal(20, match.Home!.Players.Count);
            Assert.Equal(20, match.Away!.Players.Count);
            Assert.All(match.Home.Players, player => Assert.StartsWith("Fulano H", player.Name));
            Assert.All(match.Away.Players, player => Assert.StartsWith("Fulano A", player.Name));
            Assert.DoesNotContain(game.Paths, path => Uri.UnescapeDataString(path).Contains("MatchPlayers[40]"));
            Assert.DoesNotContain(game.Paths, path => Uri.UnescapeDataString(path).Contains("MatchHomeTeamPlayers[20]"));

            // Each player has the numbers of his own row.
            Assert.Equal(103, match.Home.Players.Single(player => player.Name == "Fulano H3").Stats!.Shots);
            Assert.Equal(205, match.Away.Players.Single(player => player.Name == "Fulano A5").Stats!.Shots);
            Assert.Equal(answer != ListsAnswer.Items, match.Warnings.Any(warning => warning.Contains("one by one")));
        }
    }

    [Fact]
    public async Task When_the_game_refuses_the_lists_and_their_sizes_the_usual_sizes_are_tried_and_what_is_past_the_end_is_left_out()
    {
        var game = new LiveGame("", listsAnswer: ListsAnswer.Refuse, data: Synthetic(20, 20));

        var match = await Client(game).GetLiveMatchAsync();

        // The squads' worth asked, the items past the end failed one by one: taken as past the end, and the answer is whole.
        Assert.Equal(20, match.Home!.Players.Count);
        Assert.Equal(20, match.Away!.Players.Count);
        Assert.Contains(match.Warnings, warning => warning.Contains("read one by one"));
        Assert.DoesNotContain(match.Warnings, warning => warning.Contains("couldn't be read"));
    }

    [Fact]
    public async Task The_reads_one_by_one_share_one_turn_taking_across_all_the_lists()
    {
        var game = new LiveGame("", listsAnswer: ListsAnswer.EmptyRows, data: Synthetic(20, 20), itemDelay: TimeSpan.FromMilliseconds(15));

        await Client(game).GetLiveMatchAsync();

        Assert.InRange(game.MostAtOnce, 2, 6);
    }

    [Fact]
    public async Task A_total_deadline_ends_the_reads_one_by_one_and_what_was_not_read_is_empty_not_waited_for()
    {
        var game = new LiveGame("", listsAnswer: ListsAnswer.EmptyRows, data: Synthetic(20, 20), itemDelay: Timeout.InfiniteTimeSpan);

        // Every item read blocks until cancelled, so only the deadline can end them (no real-time race). Most rows are then empty: the answer can't be trusted, which is said, not hung on.
        var exception = await Assert.ThrowsAsync<GameUnavailableException>(
            () => Client(game, TimeSpan.FromMilliseconds(300)).GetLiveMatchAsync().WaitAsync(TimeSpan.FromSeconds(30))); // a broken deadline fails (TimeoutException) instead of hanging

        Assert.Contains("can't be trusted", exception.Message);

        // Only the reads of the first turns started: the 6 at once, all blocked until the deadline, and then no freed turn started another (the rest of the items weren't even tried).
        var itemReads = game.Paths.Select(Uri.UnescapeDataString).Count(path => path.Contains("base=Match") && path.Contains('['));
        Assert.Equal(6, itemReads);
    }

    [Fact]
    public async Task One_item_that_fails_on_the_slow_path_is_left_out_with_a_warning_and_the_rest_is_kept()
    {
        var game = new LiveGame("", listsAnswer: ListsAnswer.EmptyRows, data: Synthetic(20, 20), failingItem: "MatchPlayers[5].player");

        var match = await Client(game).GetLiveMatchAsync();

        Assert.Equal(19, match.Home!.Players.Count);
        Assert.Equal(20, match.Away!.Players.Count);
        Assert.Contains(match.Warnings, warning => warning.Contains("1 match players(s) without a name"));
        Assert.Contains(match.Warnings, warning => warning.Contains("1 of the 40 items"));
        Assert.Contains(match.Warnings, warning => warning.Contains("read one by one"));

        // The home side's player at place 6 still has his own numbers.
        Assert.Equal(106, match.Home.Players.Single(player => player.Name == "Fulano H6").Stats!.Shots);
    }

    [Fact]
    public async Task Numbers_are_matched_by_place_so_shirt_0_and_repeated_shirts_are_no_trouble()
    {
        // Every home player wears 0, and away players repeat 7 and 9.
        var data = Synthetic(23, 23, (side, i) => side == "H" ? 0 : i % 2 == 0 ? 7 : 9);

        var match = await Client(new LiveGame("", data: data)).GetLiveMatchAsync();

        Assert.Empty(match.Warnings);

        for (var i = 0; i < 11; i++)
        {
            Assert.Equal(100 + i, match.Home!.Players.Single(player => player.Name == $"Fulano H{i}").Stats!.Shots);
            Assert.Equal(200 + i, match.Away!.Players.Single(player => player.Name == $"Fulano A{i}").Stats!.Shots);
        }
    }

    [Fact]
    public async Task When_the_places_do_not_line_up_the_name_and_number_find_the_row_and_a_player_nobody_answers_for_is_warned_about()
    {
        var data = Synthetic(23, 23);

        // The home numbers list comes in another order: its first two rows swapped; and one away player has no row of his own.
        var home = data["HomeStats"]!.AsArray();
        (home[0], home[1]) = (home[1]!.DeepClone(), home[0]!.DeepClone());
        var away = data["AwayStats"]!.AsArray();
        away[4]!["Player.Name"] = "Outro Nome";
        away[4]!["SquadNumber"] = 99;

        var match = await Client(new LiveGame("", data: data)).GetLiveMatchAsync();

        Assert.Equal(100, match.Home!.Players.Single(player => player.Name == "Fulano H0").Stats!.Shots);
        Assert.Equal(101, match.Home.Players.Single(player => player.Name == "Fulano H1").Stats!.Shots);
        Assert.Equal(200 + 3, match.Away!.Players.Single(player => player.Name == "Fulano A3").Stats!.Shots);
        Assert.Null(match.Away.Players.Single(player => player.Name == "Fulano A4").Stats);
        Assert.Contains("Fulano A4", Assert.Single(match.Warnings));
    }

    [Fact]
    public async Task A_light_poll_skips_the_match_players_and_counts_cards_from_the_numbers()
    {
        var data = Synthetic(23, 23);
        data["HomeStats"]![2]!["YellowCardedInMatch"] = true;
        data["AwayStats"]![3]!["RedCardedInMatch"] = true;
        var game = new LiveGame("", data: data);

        var match = await Client(game).GetLiveMatchAsync(includePlayers: false);

        Assert.Equal(4, game.Paths.Count);
        Assert.DoesNotContain(game.Paths, path => path.Contains("MatchPlayers"));
        Assert.Empty(match.Home!.Players);
        Assert.Empty(match.Away!.Players);
        Assert.Equal(1, match.Home.YellowCards);
        Assert.Equal(1, match.Away.RedCards);
        Assert.Equal(23 * 100 + 253, match.Home.Stats.Shots);
        Assert.Empty(match.Warnings);
    }

    [Fact]
    public async Task A_list_with_no_rows_is_said_in_a_warning_and_a_busy_game_hears_of_it()
    {
        var data = Synthetic(23, 23);
        data["matchplayers"] = new JsonArray();

        var match = await Client(new LiveGame("", data: data)).GetLiveMatchAsync();

        Assert.Empty(match.Home!.Players);
        Assert.Contains("no match players", Assert.Single(match.Warnings));

        var busy = new LiveGame("", data: data, continueState: "Processing");
        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(busy).GetLiveMatchAsync());
        Assert.Contains("busy (Processing)", exception.Message);
    }

    [Fact]
    public async Task A_numbers_row_that_failed_on_the_slow_path_is_no_player_zeroed_but_a_player_without_numbers_with_a_warning()
    {
        var game = new LiveGame("", listsAnswer: ListsAnswer.EmptyRows, data: Synthetic(20, 20), failingItem: "MatchHomeTeamPlayers[3]");

        var match = await Client(game).GetLiveMatchAsync();

        Assert.Null(match.Home!.Players.Single(player => player.Name == "Fulano H3").Stats);
        Assert.Equal(104, match.Home.Players.Single(player => player.Name == "Fulano H4").Stats!.Shots);
        Assert.Contains(match.Warnings, warning => warning.Contains("Fulano H3") && warning.Contains("without numbers"));
    }

    [Fact]
    public async Task With_the_size_unknown_only_items_the_plugin_says_are_out_of_range_are_cut_a_failure_at_the_end_still_counts()
    {
        var game = new LiveGame("", listsAnswer: ListsAnswer.Refuse, data: Synthetic(20, 20), failingItem: "MatchHomeTeamPlayers[19]");

        var match = await Client(game).GetLiveMatchAsync();

        Assert.Equal(20, match.Home!.Players.Count);
        Assert.Null(match.Home.Players.Single(player => player.Name == "Fulano H19").Stats);
        Assert.Contains(match.Warnings, warning => warning.Contains("1 of the 23 items of the match's 'MatchHomeTeamPlayers'"));
    }

    [Fact]
    public async Task A_match_root_that_answers_nothing_while_the_flag_is_unsaid_is_a_slow_game_not_no_match()
    {
        var game = new LiveGame("minute-55", duringMatch: null, emptyMatch: true);

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(game).GetLiveMatchAsync());

        Assert.Contains("Ask again", exception.Message);
    }

    // A match of invented players: home "Fulano H{i}" and away "Fulano A{i}", the first eleven starting; each side's numbers
    // list has the same order, and shots are 100 + i (home) or 200 + i (away). The match players are home side first.
    private static JsonObject Synthetic(int homeCount, int awayCount, Func<string, int, int>? shirt = null)
    {
        var players = new JsonArray();
        var home = new JsonArray();
        var away = new JsonArray();

        foreach (var (side, count, stats) in new[] { ("H", homeCount, home), ("A", awayCount, away) })
        {
            for (var i = 0; i < count; i++)
            {
                var name = $"Fulano {side}{i}";
                var number = shirt?.Invoke(side, i) ?? i + 1;

                players.Add(new JsonObject
                {
                    ["Person.Name"] = name,
                    ["SquadNumber"] = number,
                    ["IsSub"] = i >= 11,
                    ["Condition"] = 90,
                    ["MatchRating"] = 6.5,
                    ["YellowCardedInMatch"] = false,
                    ["RedCardedInMatch"] = false,
                    ["Goals"] = 0,
                    ["Assists"] = 0,
                    ["CameOnMinute"] = 0,
                    ["CameOffMinute"] = 0
                });

                stats.Add(new JsonObject
                {
                    ["Player.Name"] = name,
                    ["SquadNumber"] = number,
                    ["Position"] = 1,
                    ["TotalShots"] = (side == "H" ? 100 : 200) + i,
                    ["PlayerTeamSelectionIndex"] = i < 11 ? i : -1,
                    ["YellowCardedInMatch"] = false,
                    ["RedCardedInMatch"] = false
                });
            }
        }

        return new JsonObject
        {
            ["match"] = new JsonObject
            {
                ["MatchTime"] = "30:00",
                ["MatchStatePeriod"] = "FirstHalf",
                ["MatchHomeScore"] = 1,
                ["MatchAwayScore"] = 0
            },
            ["matchplayers"] = players,
            ["HomeStats"] = home,
            ["AwayStats"] = away
        };
    }

    // ---- the fake game

    private static readonly JsonSerializerOptions ApiOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static string Json(LiveMatch match) => JsonSerializer.Serialize(match, ApiOptions);

    private static LiveMatchBridgeClient Client(LiveGame game, TimeSpan? slowPathDeadline = null, LiveMatchPositionMemory? memory = null)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });

        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        var vocabulary = new GameVocabulary(bridge);

        return new LiveMatchBridgeClient(bridge, vocabulary, new TeamInstructionReader(bridge, vocabulary), memory ?? new LiveMatchPositionMemory())
        {
            SlowPathDeadline = slowPathDeadline ?? TimeSpan.FromSeconds(20)
        };
    }

    private static JsonObject Harvest(string name) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(FixturesDirectory(), $"harvest-{name}.json"), Encoding.UTF8))!.AsObject();

    // #143: after a change on the user's side the game still names the player who left in the tactic's slot, with no position
    // or role (his mask is zeroed). The lineup shows who holds the slot now, from the match players.
    private static void Lineup(JsonObject tactic, bool inPossession, int slot, Action<JsonObject> edit) =>
        edit(tactic["lineup"]![inPossession ? "true" : "false"]!.AsArray()[slot]!.AsObject());

    // What the game sends for the slot of a player who left: the position and role as zero (never absent).
    private static void Blank(JsonObject tactic, int slot)
    {
        foreach (var phase in new[] { true, false })
        {
            Lineup(tactic, phase, slot, values =>
            {
                values["PositionValue"] = 0;
                values["RoleValue"] = 0;
            });
        }
    }

    [Fact]
    public async Task After_a_substitution_the_lineup_shows_the_substitute_in_the_slot_and_not_the_player_who_left()
    {
        var data = Harvest("minute-55");
        Change(data, "H", off: 4, on: 14, minute: 63, onMask: Mr, zeroed: true);
        var entrant = data["HomeStats"]!.AsArray()[14]!["Player.Name"]!.GetValue<string>();

        var match = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4))).GetLiveMatchAsync();
        var lineup = match.Tactic!.Lineup;

        Assert.Equal(11, lineup.Count);
        Assert.DoesNotContain(lineup, slot => slot.Player == "Dorian Mela");
        Assert.Equal(entrant, lineup[4].Player);
        Assert.Equal(4, lineup[4].Slot);

        // The role can't be read for a substitute: his position (in possession) stays, the role and the other phase are missing.
        Assert.Equal("MR", lineup[4].InPossession!.Position!.Code);
        Assert.Null(lineup[4].InPossession!.Role);
        Assert.Null(lineup[4].OutOfPossession);
        Assert.Contains(match.Warnings, warning => warning.Contains("no position or role for the lineup slot(s) 4 (" + entrant + ")"));

        // The other slots are as the game said.
        Assert.Equal("Tadeu", lineup[0].Player);
        Assert.NotNull(lineup[5].OutOfPossession?.Role);
    }

    // ---- #143: the substitute's own position and role, from the match players read with the Tactic as reference

    // The answer of `list=MatchPlayers&ref=Tactic:Tactic` rebuilt around the harvest: the opponent's rows first with -1 (as the game
    // does), then the user's own in his slots (bench from 11), with the substitute (harvest home player `on`) as in the capture's
    // substitute row, and an opponent's row that carries the same name with another position (to be told apart by the -1).
    private static void WithTacticRef(JsonObject data, int on, int minute, Action<JsonArray>? edit = null)
    {
        var fixture = Raw("match-players-tactic-ref")["items"]!.AsArray();
        var sub = fixture[2]!["values"]!.AsObject();
        var home = data["HomeStats"]!.AsArray();
        var players = data["matchplayers"]!.AsArray();
        var tactic = Raw("match-tactic")["lineup"]!["true"]!.AsArray();
        var rows = new JsonArray();

        JsonObject Row(string name, ulong position, JsonNode? role, int index, bool subbedOn, int cameOn) => new()
        {
            ["values"] = new JsonObject
            {
                ["player.Person.Name"] = name,
                ["player.Position"] = position,
                ["player.PositionRole"] = role,
                ["player.PlayerTeamSelectionIndex"] = index,
                ["player.MatchWasSubbedOn"] = subbedOn,
                ["player.MatchWasSubbedOff"] = false,
                ["player.CameOnMinute"] = cameOn,
                ["player.CameOffMinute"] = 0
            }
        };

        var entrant = players[on]!["Person.Name"]!.GetValue<string>();

        rows.Add(Row("Adversario Um", 1, 1, -1, false, 0));
        rows.Add(Row(entrant, 16384, 2048, -1, true, minute));

        for (var i = 0; i < home.Count; i++)
        {
            var name = players[i]!["Person.Name"]!.GetValue<string>();
            var slot = home[i]!["PlayerTeamSelectionIndex"]!.GetValue<int>();

            rows.Add(i == on
                ? Row(entrant, sub["player.Position"]!.GetValue<ulong>(), sub["player.PositionRole"]!.DeepClone(), 19, true, minute)
                : slot is >= 0 and < 11
                    ? Row(name, tactic[slot]!["PositionValue"]!.GetValue<ulong>(), tactic[slot]!["RoleValue"]!.DeepClone(), slot, false, 0)
                    : Row(name, 0, false, 11 + i, false, 0));
        }

        edit?.Invoke(rows);
        data["tacticRef"] = rows;
    }

    [Fact]
    public async Task A_substitutes_slot_gets_his_own_position_and_role_in_possession_from_the_match_players()
    {
        var data = Harvest("minute-55");
        Change(data, "H", off: 4, on: 14, minute: 63, onMask: Mr, zeroed: true);
        WithTacticRef(data, on: 14, minute: 63);
        var entrant = data["HomeStats"]!.AsArray()[14]!["Player.Name"]!.GetValue<string>();

        var game = new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4));
        var match = await Client(game).GetLiveMatchAsync();
        var slot = match.Tactic!.Lineup[4];

        // His own row (1049600 / role 512, the same as slot 7's), not the opponent's namesake nor the position the numbers row gave (MR).
        Assert.Equal(entrant, slot.Player);
        Assert.Equal(match.Tactic.Lineup[7].InPossession!.Position!.Code, slot.InPossession!.Position!.Code);
        Assert.NotEqual("MR", slot.InPossession.Position.Code);
        Assert.NotNull(slot.InPossession.Role);
        Assert.Equal(match.Tactic.Lineup[7].InPossession!.Role, slot.InPossession.Role);
        Assert.Null(slot.OutOfPossession);
        Assert.Null(slot.Uncertain);
        Assert.DoesNotContain(match.Warnings, warning => warning.Contains("no position or role"));
        Assert.Contains(match.Warnings, warning => warning.Contains("4 (" + entrant + ")") && warning.Contains("out of possession"));
        Assert.Equal(1, game.Paths.Count(path => Uri.UnescapeDataString(path).Contains("ref=Tactic:Tactic")));
        Assert.Contains("contexts=true", game.Paths.Single(path => Uri.UnescapeDataString(path).Contains("ref=Tactic:Tactic")));
    }

    [Fact]
    public async Task A_substitute_who_leaves_keeps_the_in_possession_position_of_his_own_row_not_the_numbers_row_one()
    {
        var memory = new LiveMatchPositionMemory();
        var data = Harvest("minute-55");
        Change(data, "H", off: 4, on: 14, minute: 63, onMask: Mr, zeroed: true);
        WithTacticRef(data, on: 14, minute: 63);
        var entrant = data["HomeStats"]!.AsArray()[14]!["Player.Name"]!.GetValue<string>();

        var first = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4)), memory: memory).GetLiveMatchAsync();
        var own = first.Tactic!.Lineup[4].InPossession!.Position!.Code;

        Assert.NotEqual("MR", own);

        // He leaves in turn; the game zeroes his position, so the memory is all that is left of where he played.
        Change(data, "H", off: 14, on: 15, minute: 70, onMask: 0, zeroed: true);
        var match = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4)), memory: memory).GetLiveMatchAsync();
        var off = Of(match, entrant);

        Assert.Equal(own, off.Position!.Code);
        Assert.Equal("lastSeen", off.PositionFrom);
    }

    // A role mask past 2^53 (slot 6's, 72057594037927936 = 2^56) must be read whole, not through a double.
    [Fact]
    public async Task A_substitutes_role_mask_past_two_to_the_53_is_read_exactly()
    {
        var data = Harvest("minute-55");
        Change(data, "H", off: 4, on: 14, minute: 63, onMask: Mr, zeroed: true);
        WithTacticRef(data, on: 14, minute: 63, rows =>
        {
            var row = rows.Single(row => row!["values"]!["player.PlayerTeamSelectionIndex"]!.GetValue<int>() == 19)!["values"]!;
            row["player.Position"] = 2098176UL;
            row["player.PositionRole"] = 72057594037927936UL;
        });

        var match = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4))).GetLiveMatchAsync();

        Assert.NotNull(match.Tactic!.Lineup[6].InPossession!.Role);
        Assert.Equal(match.Tactic.Lineup[6].InPossession!.Role, match.Tactic.Lineup[4].InPossession!.Role);
        Assert.Equal(match.Tactic.Lineup[6].InPossession!.Position!.Code, match.Tactic.Lineup[4].InPossession!.Position!.Code);
    }

    // His row with a position but the role sent as false (as the game does for players with no role): his position, the role
    // said missing, not claimed.
    [Fact]
    public async Task A_substitutes_row_with_no_role_gives_his_position_and_says_the_role_is_missing()
    {
        var data = Harvest("minute-55");
        Change(data, "H", off: 4, on: 14, minute: 63, onMask: Mr, zeroed: true);
        WithTacticRef(data, on: 14, minute: 63, rows =>
            rows.Single(row => row!["values"]!["player.PlayerTeamSelectionIndex"]!.GetValue<int>() == 19)!["values"]!["player.PositionRole"] = false);

        var match = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4))).GetLiveMatchAsync();
        var slot = match.Tactic!.Lineup[4];

        Assert.Equal(match.Tactic.Lineup[7].InPossession!.Position!.Code, slot.InPossession!.Position!.Code);
        Assert.Null(slot.InPossession.Role);
        Assert.Contains(match.Warnings, warning => warning.Contains("no position or role for the lineup slot(s) 4"));
        Assert.DoesNotContain(match.Warnings, warning => warning.Contains("are held by a substitute: his position and role"));
    }

    [Fact]
    public async Task The_other_slots_are_as_the_game_said_when_the_substitutes_row_is_read()
    {
        var data = Harvest("minute-55");
        Change(data, "H", off: 4, on: 14, minute: 63, onMask: Mr, zeroed: true);
        var without = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4))).GetLiveMatchAsync();

        WithTacticRef(data, on: 14, minute: 63);
        var with = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4))).GetLiveMatchAsync();

        foreach (var slot in Enumerable.Range(0, 11).Where(slot => slot != 4))
        {
            Assert.Equal(JsonSerializer.Serialize(without.Tactic!.Lineup[slot], ApiOptions), JsonSerializer.Serialize(with.Tactic!.Lineup[slot], ApiOptions));
        }
    }

    [Fact]
    public async Task A_substitute_whose_name_is_twice_among_the_users_players_is_not_told_from_his_namesake()
    {
        var data = Harvest("minute-55");
        Change(data, "H", off: 4, on: 14, minute: 63, onMask: Mr, zeroed: true);
        WithTacticRef(data, on: 14, minute: 63, rows =>
        {
            var twin = rows.Single(row => row!["values"]!["player.PlayerTeamSelectionIndex"]!.GetValue<int>() == 19)!.DeepClone();
            twin["values"]!["player.PlayerTeamSelectionIndex"] = 20;
            rows.Add(twin);
        });

        var match = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4))).GetLiveMatchAsync();

        // As without his row: the numbers row's position, no role.
        Assert.Equal("MR", match.Tactic!.Lineup[4].InPossession!.Position!.Code);
        Assert.Null(match.Tactic.Lineup[4].InPossession!.Role);
        Assert.Contains(match.Warnings, warning => warning.Contains("no position or role for the lineup slot(s) 4"));
    }

    [Fact]
    public async Task A_blank_slot_nobody_replaced_stays_uncertain_even_with_the_substitutes_rows_read()
    {
        var data = Harvest("minute-55");
        WithTacticRef(data, on: 14, minute: 63);
        var named = data["HomeStats"]!.AsArray()[4]!["Player.Name"]!.GetValue<string>();

        var match = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4))).GetLiveMatchAsync();

        Assert.True(match.Tactic!.Lineup[4].Uncertain);
        Assert.Equal(named, match.Tactic.Lineup[4].Player);
        Assert.Null(match.Tactic.Lineup[4].InPossession);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Without_the_substitutes_rows_the_lineup_is_as_before(bool refusedWithAnError)
    {
        var data = Harvest("minute-55");
        Change(data, "H", off: 4, on: 14, minute: 63, onMask: Mr, zeroed: true);

        if (refusedWithAnError)
        {
            data["tacticRefFails"] = true;
        }

        var match = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4))).GetLiveMatchAsync();
        var entrant = data["HomeStats"]!.AsArray()[14]!["Player.Name"]!.GetValue<string>();

        Assert.Equal("MR", match.Tactic!.Lineup[4].InPossession!.Position!.Code);
        Assert.Null(match.Tactic.Lineup[4].InPossession!.Role);
        Assert.Contains(match.Warnings, warning => warning.Contains("no position or role for the lineup slot(s) 4 (" + entrant + ")"));
    }

    // #143: a read in the middle of a substitution: the tactic's slot is blank but the players list still has the player who is
    // leaving on the pitch there, so nothing explains the blank slot.
    [Fact]
    public async Task A_blank_slot_nobody_replaced_is_flagged_uncertain_with_a_warning_to_ask_again()
    {
        var data = Harvest("minute-55");
        var named = data["HomeStats"]!.AsArray()[4]!["Player.Name"]!.GetValue<string>();

        var match = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4))).GetLiveMatchAsync();
        var slot = match.Tactic!.Lineup[4];

        Assert.Equal(named, slot.Player);
        Assert.True(slot.Uncertain);
        Assert.Contains(match.Warnings, warning => warning.Contains("mid-update") && warning.Contains("4 (" + named + ")"));
        Assert.Null(match.Tactic.Lineup[5].Uncertain);
    }

    [Fact]
    public async Task A_slot_the_game_does_answer_for_keeps_its_position_and_role_whoever_holds_it()
    {
        var data = Harvest("minute-55");
        Change(data, "H", off: 4, on: 14, minute: 63, onMask: Mr, zeroed: true);

        var match = await Client(new LiveGame("", data: data)).GetLiveMatchAsync();
        var slot = match.Tactic!.Lineup[4];

        Assert.Equal(data["HomeStats"]!.AsArray()[14]!["Player.Name"]!.GetValue<string>(), slot.Player);
        Assert.NotNull(slot.InPossession!.Role);
        Assert.NotNull(slot.OutOfPossession!.Position);
        Assert.DoesNotContain(match.Warnings, warning => warning.Contains("no position or role"));
    }

    [Fact]
    public async Task A_slot_whose_player_was_sent_off_and_not_replaced_is_left_out_of_the_lineup()
    {
        var data = Harvest("minute-55");
        var row = data["HomeStats"]!.AsArray()[4]!.AsObject();
        row["PlayerTeamSelectionIndex"] = -1;
        row["Position"] = 0;
        data["matchplayers"]!.AsArray()[4]!["CameOffMinute"] = 61;
        data["matchplayers"]!.AsArray()[4]!["RedCardedInMatch"] = true;

        var match = await Client(new LiveGame("", data: data, editTactic: tactic => Blank(tactic, 4))).GetLiveMatchAsync();

        Assert.Equal(LivePlayerStatus.SentOff, Of(match, "Dorian Mela").Status);
        Assert.Equal(10, match.Tactic!.Lineup.Count);
        Assert.DoesNotContain(match.Tactic.Lineup, slot => slot.Slot == 4 || slot.Player == "Dorian Mela");
    }

    [Fact]
    public async Task A_name_of_a_player_on_the_pitch_in_another_slot_is_kept_with_a_warning()
    {
        var data = Harvest("minute-55");
        var other = data["HomeStats"]!.AsArray()[2]!["Player.Name"]!.GetValue<string>();

        var match = await Client(new LiveGame("", data: data, editTactic: tactic =>
            tactic["lineup"]!["true"]!.AsArray()[4]!["PlayerFromTeamSelectionIndex.Name"] = other)).GetLiveMatchAsync();

        Assert.Equal(other, match.Tactic!.Lineup[4].Player);
        Assert.Contains(match.Warnings, warning => warning.Contains("on the pitch in another slot") && warning.Contains("4 (" + other));
    }

    // The out-of-possession entries come in that formation's own slot order (see LineupPairing): here its slot 1 holds the
    // entry of the player in slot 8 and the other way round, so slot 1's player (a right back) must not get an attacking
    // midfielder's position and role. Every other slot has the same position in both phases.
    [Fact]
    public async Task Out_of_possession_entries_in_another_slot_order_are_paired_with_the_right_slot()
    {
        void Same(JsonObject tactic)
        {
            var with = tactic["lineup"]!["true"]!.AsArray();
            var without = tactic["lineup"]!["false"]!.AsArray();

            for (var i = 0; i < with.Count; i++)
            {
                without[i]!["PositionValue"] = with[i]!["PositionValue"]!.GetValue<ulong>();
            }
        }

        var straight = await Client(new LiveGame("minute-55", editTactic: Same)).GetLiveMatchAsync();
        var reordered = await Client(new LiveGame("minute-55", editTactic: tactic =>
        {
            Same(tactic);
            var without = tactic["lineup"]!["false"]!.AsArray();
            var first = without[1]!.DeepClone();
            var second = without[8]!.DeepClone();
            without[1] = second;
            without[8] = first;
        })).GetLiveMatchAsync();

        foreach (var slot in new[] { 1, 8 })
        {
            var expected = straight.Tactic!.Lineup[slot].OutOfPossession!;
            var actual = reordered.Tactic!.Lineup[slot].OutOfPossession!;

            Assert.Equal(straight.Tactic.Lineup[slot].InPossession!.Position, actual.Position);
            Assert.Equal(expected.Position, actual.Position);
            Assert.Equal(expected.Role, actual.Role);
        }

        Assert.Empty(reordered.Warnings);
    }

    private static JsonObject Raw(string name) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(FixturesDirectory(), name + ".json"), Encoding.UTF8))!.AsObject();

    // The reads of the match and its players, apart from the tactic's and the game's names for it.
    private static List<string> MatchPaths(LiveGame game) => game.Paths
        .Where(path => !path.StartsWith("/enums") && !path.StartsWith("/instructions") && !path.StartsWith("/names")
            && !path.Contains("base=Tactic"))
        .ToList();

    private static string TacticsFixtures([CallerFilePath] string path = "") =>
        Path.Combine(Path.GetDirectoryName(path)!, "Fixtures", "Tactics");

    private static string FixturesDirectory([CallerFilePath] string path = "") =>
        Path.Combine(Path.GetDirectoryName(path)!, "Fixtures", "LiveMatch");

    private enum ListsAnswer { Items, EmptyRows, Refuse, RefuseButSizes, NamelessPlayers, OneNamelessPlayer }

    // The plugin during a match: the game's flag, the Match, the lists of its players (or each item by itself), and the
    // Continue button's state. The values are a harvest's; the match's context is the raw match-wide read.
    private sealed class LiveGame(
        string harvest, bool? duringMatch = true, HttpStatusCode matchStatus = HttpStatusCode.OK, string continueState = "CanContinue",
        ListsAnswer listsAnswer = ListsAnswer.Items, JsonObject? data = null, string matchError = "The game didn't send 'Match' in time.",
        HttpStatusCode flagStatus = HttpStatusCode.OK, TimeSpan? itemDelay = null, string? failingItem = null, bool emptyMatch = false,
        bool tacticRefused = false, bool instructionCatalogRefused = false, Action<JsonObject>? editTactic = null) : HttpMessageHandler
    {
        private readonly JsonObject _data = data ?? Harvest(harvest);
        private readonly object _lock = new();
        private int _reading;

        public List<string> Paths { get; } = [];

        /// <summary>The most item reads the game had going at once.</summary>
        public int MostAtOnce { get; private set; }

        public int ContinueReads => Paths.Count(path => path.StartsWith("/get?root=continue"));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            var query = Uri.UnescapeDataString(path);
            var isItem = IndexOf(query) is not null;

            lock (_lock)
            {
                Paths.Add(path);

                if (isItem)
                {
                    MostAtOnce = Math.Max(MostAtOnce, ++_reading);
                }
            }

            try
            {
                if (isItem && itemDelay is { } delay)
                {
                    await Task.Delay(delay, cancellationToken);
                }

                var (status, body) = Answer(query);
                return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            }
            finally
            {
                if (isItem)
                {
                    lock (_lock)
                    {
                        _reading--;
                    }
                }
            }
        }

        private (HttpStatusCode, string) Answer(string query)
        {
            if (query.StartsWith("/get?root=continue"))
            {
                return (HttpStatusCode.OK, "{\"values\":{\"State\":\"" + continueState + "\"}}");
            }

            if (query.StartsWith("/get?root=game"))
            {
                if (flagStatus != HttpStatusCode.OK)
                {
                    return (flagStatus, "The game didn't send 'IsDuringMatch' in time.");
                }

                var value = duringMatch is { } flag ? (flag ? "true" : "false") : "null";
                return (HttpStatusCode.OK, "{\"values\":{\"IsDuringMatch\":" + value + "}}");
            }

            if (instructionCatalogRefused && query.StartsWith("/instructions"))
            {
                return (HttpStatusCode.InternalServerError, "The game didn't send 'Instructions' in time (its tactics screen isn't open).");
            }

            if (query.StartsWith("/enums") || query.StartsWith("/instructions") || query.StartsWith("/names"))
            {
                return (HttpStatusCode.OK, File.ReadAllText(Path.Combine(TacticsFixtures(), query.StartsWith("/enums") ? "enums.json" : query.StartsWith("/names") ? "names.json" : "instructions.json"), Encoding.UTF8));
            }

            if (query.Contains("base=Tactic"))
            {
                return tacticRefused
                    ? (HttpStatusCode.InternalServerError, "The game didn't send 'Tactic' in time (or it isn't a record).")
                    : (HttpStatusCode.OK, TacticRead(query));
            }

            if (matchStatus != HttpStatusCode.OK && !query.Contains("base=") && !query.Contains("list="))
            {
                return (matchStatus, matchError);
            }

            if (!query.Contains("base=") && !query.Contains("list="))
            {
                return (HttpStatusCode.OK, Record(emptyMatch ? new JsonObject() : MatchValues(), null));
            }

            if (query.Contains("ref=Tactic:Tactic"))
            {
                return _data["tacticRef"] is JsonArray rows
                    ? (HttpStatusCode.OK, new JsonObject { ["count"] = rows.Count, ["items"] = rows.DeepClone() }.ToJsonString())
                    : _data["tacticRefFails"] is not null
                        ? (HttpStatusCode.InternalServerError, "The game didn't send 'Tactic' in time.")
                        : (HttpStatusCode.BadRequest, "Nothing to list.");
            }

            var index = IndexOf(query);

            if (index is not null)
            {
                if (failingItem is not null && query.Contains(failingItem))
                {
                    return (HttpStatusCode.InternalServerError, "The game didn't send the item in time.");
                }

                // An index past the end of the list is the plugin's ArgumentException, answered as a bad request.
                return index.Value >= RowsOf(query).Count
                    ? (HttpStatusCode.BadRequest, $"'{(query.Contains("MatchPlayers") ? "MatchPlayers" : "list")}' has {RowsOf(query).Count} items; [{index}] must be 0 to {RowsOf(query).Count - 1}.")
                    : (HttpStatusCode.OK, ItemRead(query, index.Value));
            }

            if (listsAnswer == ListsAnswer.Refuse || listsAnswer == ListsAnswer.RefuseButSizes && !query.Contains("take=0"))
            {
                return (HttpStatusCode.BadRequest, "Nothing to list.");
            }

            return (HttpStatusCode.OK, ListRead(query));
        }

        // The match's own tactic, as the plugin answered it with the user's manager and team passed as contexts.
        private string TacticRead(string query)
        {
            var tactic = Raw("match-tactic");
            editTactic?.Invoke(tactic);
            var phase = query.Contains("InPossession:true") ? "true" : "false";

            if (query.Contains("each=TeamInstructionID"))
            {
                var items = new JsonArray(tactic["teamInstructions"]!.AsArray().Select((values, id) => (JsonNode)new JsonObject
                {
                    ["values"] = values!.DeepClone(),
                    ["context"] = new JsonObject { ["TeamInstructionID"] = id }
                }).ToArray());

                return new JsonObject { ["count"] = items.Count, ["items"] = items }.ToJsonString();
            }

            if (query.Contains("each=TeamSelectionIndex"))
            {
                var items = new JsonArray(tactic["lineup"]![phase]!.AsArray().Select((values, index) => (JsonNode)new JsonObject
                {
                    ["values"] = values!.DeepClone(),
                    ["context"] = new JsonObject { ["TeamSelectionIndex"] = index }
                }).ToArray());

                return new JsonObject { ["count"] = items.Count, ["items"] = items }.ToJsonString();
            }

            return Record(query.Contains("FormationName") ? tactic["formation"]![phase]!.AsObject().DeepClone().AsObject() : tactic["whole"]!.AsObject().DeepClone().AsObject(), null);
        }

        // The Match: the raw wide read's context, with the harvest's clock, period and score over it.
        private JsonObject MatchValues()
        {
            var values = Raw("match-wide")["values"]!.AsObject().DeepClone().AsObject();

            foreach (var pair in _data["match"]!.AsObject())
            {
                if (pair.Key is "KickoffTime" or "MatchTime" or "MatchTimeWithoutAddedTime" or "MatchStatePeriod" or "MatchHomeScore" or "MatchAwayScore" or "MatchInjuryTime")
                {
                    values[pair.Key] = pair.Value?.DeepClone();
                }
            }

            values["MatchHomeTeamName"] = values["MatchHumanTeam.Name"]!.DeepClone();
            values["MatchAwayTeamName"] = values["TeamOpponent.Name"]!.DeepClone();
            return values;
        }

        private static string Record(JsonObject values, JsonArray? pending)
        {
            var record = new JsonObject { ["values"] = values };

            if (pending is not null)
            {
                record["pending"] = pending;
            }

            return record.ToJsonString();
        }

        private JsonArray RowsOf(string query) =>
            query.Contains("MatchPlayers") ? _data["matchplayers"]!.AsArray()
            : _data[query.Contains("MatchHomeTeamPlayers") ? "HomeStats" : "AwayStats"]!.AsArray();

        private static int? IndexOf(string query)
        {
            var open = query.IndexOf('[');
            return open > 0 && query.Contains("base=") ? int.Parse(query[(open + 1)..query.IndexOf(']')]) : null;
        }

        // A read of one item by its place: the harvest's values as the plugin answered them.
        private string ItemRead(string query, int index)
        {
            if (query.Contains("base=MatchPlayers["))
            {
                var row = _data["matchplayers"]![index]!.AsObject();
                return Record(Values(row, "i", "uid", "pending"), row["pending"]?.DeepClone().AsArray());
            }

            var stats = _data[query.Contains("MatchHomeTeamPlayers[") ? "HomeStats" : "AwayStats"]![index]!.AsObject();
            return Record(Values(stats, "i"), null);
        }

        // The list reads, synthesised: each item's values under the path asked (the players' under "player.").
        private string ListRead(string query)
        {
            JsonArray rows;
            var prefix = "";

            if (query.Contains("list=MatchPlayers"))
            {
                rows = _data["matchplayers"]!.AsArray();
                prefix = "player.";
            }
            else
            {
                rows = _data[query.Contains("list=MatchHomeTeamPlayers") ? "HomeStats" : "AwayStats"]!.AsArray();
            }

            var items = new JsonArray();
            var take = query.Contains("take=0") ? 0 : rows.Count;

            for (var i = 0; i < take; i++)
            {
                JsonObject values = listsAnswer == ListsAnswer.EmptyRows ? new JsonObject() : Values(rows[i]!.AsObject(), "i", "uid", "pending", "Performance");

                if (prefix.Length > 0)
                {
                    values = new JsonObject(values.Select(pair => KeyValuePair.Create(prefix + pair.Key, pair.Value?.DeepClone())));
                }

                var nameless = listsAnswer == ListsAnswer.NamelessPlayers && prefix.Length > 0 || listsAnswer == ListsAnswer.OneNamelessPlayer && prefix.Length > 0 && i == 3;

                if (nameless)
                {
                    values.Remove(prefix + "Person.Name");
                }

                items.Add(new JsonObject { ["values"] = values });
            }

            return new JsonObject { ["count"] = items.Count, ["total"] = rows.Count, ["items"] = items }.ToJsonString();
        }

        private static JsonObject Values(JsonObject row, params string[] leaveOut) =>
            new(row.Where(pair => !leaveOut.Contains(pair.Key)).Select(pair => KeyValuePair.Create(pair.Key, pair.Value?.DeepClone())));
    }

    // A small match built by hand, for the service and the response.
    private sealed class LiveMatchBuilder
    {
        public LiveMatch Match() => new()
        {
            InMatch = true,
            Period = "FirstHalf",
            Clock = "12:00",
            Minute = 12,
            HomeGoals = 1,
            AwayGoals = 0,
            Home = Team("Real Vilanova", true),
            Away = Team("Atlético Serrano", false)
        };

        private static LiveMatchTeam Team(string name, bool human) => new()
        {
            Name = name,
            IsHuman = human,
            Stats = new LiveMatchStats { Shots = 7, ExpectedGoals = 0.5849999, DistanceKm = 12.3456 },
            Players = [new LiveMatchPlayer { Name = "A", SquadNumber = 1, Status = LivePlayerStatus.OnPitch }]
        };
    }
}
