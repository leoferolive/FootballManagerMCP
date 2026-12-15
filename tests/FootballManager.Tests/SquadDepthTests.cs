using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using Mapster;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

// The depth chart: the role tables cut to a slot's positions and roles, with the squad's availability on each candidate.
public class SquadDepthTests
{
    private readonly ITacticsGameClient _game = Substitute.For<ITacticsGameClient>();
    private readonly ISquadGameClient _squad = Substitute.For<ISquadGameClient>();
    private readonly SquadDepthService _service;

    private static readonly TacticalPosition Dc = new(PitchPosition.DC);
    private static readonly TacticalPosition St = new(PitchPosition.ST);

    public SquadDepthTests()
    {
        _service = new SquadDepthService(_game, _squad);

        _game.GetTacticsAsync(Arg.Any<int?>(), Arg.Any<CancellationToken>()).Returns(new TeamTactics
        {
            TeamName = "Real Vilanova",
            Slots =
            [
                new TacticSlot { Slot = 1, Name = "Main", IsActive = true },
                new TacticSlot
                {
                    Slot = 2,
                    Name = "Plan B",
                    Lineup =
                    [
                        new SlotPosition { Index = 0, InPossession = "DC (CBD)", Position = Dc },
                        new SlotPosition { Index = 1, InPossession = "PL (AF)", Position = St },
                        new SlotPosition { Index = 2, InPossession = "???", Position = null }
                    ]
                }
            ],
            Active = new ActiveTactic
            {
                InPossessionFormation = "4-4-2",
                OutOfPossessionFormation = "4-4-2",
                Lineup =
                [
                    new LineupPosition
                    {
                        Index = 0, PlayerId = 1, PlayerName = "Starter",
                        InPossession = new PositionAssignment { Position = Dc, RoleKey = "BallPlayingCentreBack" },
                        OutOfPossession = new PositionAssignment { Position = Dc, RoleKey = "CentreBack" }
                    }
                ]
            }
        });

        _game.GetRoleFitAsync(PitchPosition.DC, true, Arg.Any<CancellationToken>()).Returns(Fit(PitchPosition.DC, true,
            Role("BallPlayingCentreBack", "BPD", Rated(1, 12), Rated(2, 16), Rated(3, 14), Rated(4, 9)),
            Role("CentreBack", "CBD", Rated(1, 10)),
            Role("Stopper", "CBD", Rated(2, 11))));
        _game.GetRoleFitAsync(PitchPosition.DC, false, Arg.Any<CancellationToken>()).Returns(Fit(PitchPosition.DC, false,
            Role("CentreBack", "CBD", Rated(1, 15), Rated(2, 13))));
        _game.GetRoleFitAsync(PitchPosition.ST, true, Arg.Any<CancellationToken>()).Returns(Fit(PitchPosition.ST, true,
            Role("AdvancedForward", "AF", Rated(3, 17))));

        _squad.GetSquadAsync(default!, default, default, default!, default, default).ReturnsForAnyArgs(new Squad
        {
            TeamName = "Real Vilanova",
            Players =
            [
                new Player { Id = 1, Name = "P1", Condition = 95, MatchSharpness = 90 },
                new Player
                {
                    Id = 2, Name = "P2", IsInjured = true, Statuses = [new PlayerStatus { Key = "InjuredNotInTraining", Label = "Injured" }]
                },
                new Player { Id = 3, Name = "P3", Condition = 80, MatchSharpness = 70 }
            ]
        });
    }

    private static PlayerRoleRating Rated(int id, int rating) => new() { PlayerId = id, Name = $"P{id}", Rating = new Rating(rating, rating) };

    private static RoleCandidates Role(string key, string shortName, params PlayerRoleRating[] players) =>
        new() { Key = key, Role = key, ShortName = shortName, Players = [.. players] };

    private static RoleFit Fit(PitchPosition position, bool inPossession, params RoleCandidates[] roles) =>
        new() { Position = position, InPossession = inPossession, Roles = [.. roles] };

    [Fact]
    public async Task The_active_slot_lists_both_phases_by_role_key_with_the_best_first()
    {
        var depth = (await _service.GetSquadDepthAsync(null, top: 2)).Value;

        Assert.True(depth.IsActive);
        Assert.True(depth.OutOfPossessionIncluded);
        Assert.Null(depth.Note);

        var slot = Assert.Single(depth.Positions);
        Assert.Equal([2, 3], slot.InPossession!.Candidates.Select(c => c.PlayerId));
        Assert.Equal("BallPlayingCentreBack", slot.InPossession.RoleKey);
        Assert.Equal([1, 2], slot.OutOfPossession!.Candidates.Select(c => c.PlayerId));
        Assert.True(slot.InPossession.RoleKnown);
        Assert.False(slot.InPossession.Candidates[0].IsStarter);
        Assert.True(slot.OutOfPossession.Candidates[0].IsStarter);
        Assert.Equal(0, slot.OutOfPossession.Candidates[0].LineupIndex);
        Assert.Equal(95, slot.OutOfPossession.Candidates[0].Player!.Condition);
        Assert.True(slot.InPossession.Candidates[0].Player!.IsInjured);
    }

    [Fact]
    public async Task Squad_warnings_and_unread_statuses_are_passed_on()
    {
        _squad.GetSquadAsync(default!, default, default, default!, default, default).ReturnsForAnyArgs(new Squad
        {
            TeamName = "Real Vilanova",
            Warnings = ["the game was busy"],
            Players = [new Player { Id = 2, Name = "P2", StatusesUnread = true }]
        });

        var depth = (await _service.GetSquadDepthAsync(null)).Value;

        Assert.Equal(2, depth.Warnings.Count);
        Assert.Contains("the game was busy", depth.Warnings);
        Assert.Contains("unread", depth.Warnings[1]);
    }

    [Fact]
    public async Task An_inactive_slot_is_in_possession_only_and_finds_a_role_by_its_unique_abbreviation()
    {
        var depth = (await _service.GetSquadDepthAsync(2, top: 3)).Value;

        Assert.False(depth.OutOfPossessionIncluded);
        Assert.Contains("Out-of-possession", depth.Note);
        Assert.All(depth.Positions, position => Assert.Null(position.OutOfPossession));

        // "AF" is one role's abbreviation: found.
        var striker = depth.Positions.Single(p => p.Index == 1).InPossession!;
        Assert.Equal("AdvancedForward", striker.RoleKey);
        Assert.Equal([3], striker.Candidates.Select(c => c.PlayerId));
    }

    [Fact]
    public async Task An_abbreviation_that_two_roles_share_gives_no_role_instead_of_a_guess()
    {
        var depth = (await _service.GetSquadDepthAsync(2)).Value;

        // "CBD" is the abbreviation of CentreBack and Stopper.
        var back = depth.Positions.Single(p => p.Index == 0).InPossession!;
        Assert.Equal(PitchPosition.DC, back.Position!.Position);
        Assert.False(back.RoleKnown);
        Assert.Null(back.RoleKey);
        Assert.Empty(back.Candidates);
    }

    [Fact]
    public async Task A_position_that_cannot_be_told_has_no_candidates_and_the_note_names_the_slot()
    {
        var depth = (await _service.GetSquadDepthAsync(2)).Value;

        var unknown = depth.Positions.Single(p => p.Index == 2).InPossession!;
        Assert.Null(unknown.Position);
        Assert.Empty(unknown.Candidates);
        Assert.Contains("(2)", depth.Note);
    }

    [Fact]
    public async Task The_response_carries_the_squads_next_match_availability()
    {
        var depth = (await _service.GetSquadDepthAsync(null, top: 2)).Value;
        FootballManager.Api.Mappings.MapsterSetup.Ensure();

        var response = depth.Adapt<FootballManager.Api.Responses.Tactics.SquadDepthResponse>();

        var injured = response.Positions[0].InPossession!.Candidates[0];
        Assert.Equal(2, injured.PlayerId);
        Assert.True(injured.IsInjured);
        Assert.False(injured.NextMatch!.Available);
        Assert.Null(response.Positions[0].InPossession!.Candidates[1].IsInjured);
        Assert.True(response.Positions[0].InPossession!.Candidates[1].NextMatch!.Available);
        Assert.Equal("DC", response.Positions[0].InPossession!.Position);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(4, 3)]
    [InlineData(1, 0)]
    [InlineData(1, 41)]
    public async Task A_slot_or_top_out_of_range_is_refused_without_reading_the_game(int slot, int top)
    {
        var result = await _service.GetSquadDepthAsync(slot, top);

        Assert.True(result.HasError<ValidationError>());
        await _game.DidNotReceiveWithAnyArgs().GetTacticsAsync(default, default);
    }

    [Fact]
    public async Task A_slot_that_holds_no_tactic_is_refused()
    {
        var result = await _service.GetSquadDepthAsync(3);

        Assert.True(result.HasError<ValidationError>());
    }

    [Fact]
    public async Task A_game_that_cannot_be_reached_is_reported()
    {
        _game.GetTacticsAsync(Arg.Any<int?>(), Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("closed"));

        Assert.True((await _service.GetSquadDepthAsync()).HasError<GameUnavailableError>());
    }
}
