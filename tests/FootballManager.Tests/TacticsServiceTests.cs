using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Database;
using FootballManager.Domain.Matches;
using FootballManager.Domain.Messages;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

public class TacticsServiceTests
{
    private readonly ITacticsGameClient _game = Substitute.For<ITacticsGameClient>();
    private readonly TacticsService _service;

    public TacticsServiceTests()
    {
        _service = new TacticsService(_game);
    }

    private static PlayerRoleRating Candidate(int id, int min, int max) => new() { PlayerId = id, Name = $"P{id}", Rating = new Rating(min, max) };

    [Fact]
    public async Task Role_options_are_listed_best_first_and_unrated_ones_last()
    {
        var position = new LineupPosition
        {
            InPossession = new PositionAssignment
            {
                RoleOptions =
                [
                    new RoleRating { Role = "Unrated" },
                    new RoleRating { Role = "Low", Rating = new Rating(8, 10) },
                    new RoleRating { Role = "High", Rating = new Rating(12, 15) },
                    new RoleRating { Role = "WiderHigh", Rating = new Rating(10, 15) }
                ]
            }
        };
        _game.GetTacticsAsync(default).ReturnsForAnyArgs(new TeamTactics
        {
            TeamName = "Ituano",
            Active = new ActiveTactic { Lineup = [position] }
        });

        var tactics = (await _service.GetTacticsAsync()).Value;

        Assert.Equal(["High", "WiderHigh", "Low", "Unrated"], tactics.Active.Lineup[0].InPossession.RoleOptions.Select(r => r.Role));
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable_for_the_tactics()
    {
        _game.GetTacticsAsync(default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetTacticsAsync()).Errors.Single());
    }

    [Theory]
    [InlineData("Striker")]
    [InlineData("3")]
    [InlineData("")]
    public async Task A_position_that_is_not_on_the_pitch_is_refused(string position)
    {
        var result = await _service.GetRoleFitAsync(position, true);

        Assert.Equal("position", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
        await _game.DidNotReceiveWithAnyArgs().GetRoleFitAsync(default, default, default);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(TacticsService.MaxPlayersPerRole + 1)]
    public async Task A_count_out_of_range_is_refused(int top)
    {
        var result = await _service.GetRoleFitAsync("DC", true, top);

        Assert.Equal("top", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
    }

    [Fact]
    public async Task Each_role_keeps_its_best_players_only_and_the_position_is_read_whatever_its_case()
    {
        _game.GetRoleFitAsync(PitchPosition.DC, false, Arg.Any<CancellationToken>()).Returns(new RoleFit
        {
            Position = PitchPosition.DC,
            Roles =
            [
                new RoleCandidates { Role = "Stopper", Players = [Candidate(1, 8, 10), Candidate(2, 12, 14), Candidate(3, 9, 14), Candidate(4, 15, 15)] }
            ]
        });

        var fit = (await _service.GetRoleFitAsync("dc", false, 3)).Value;

        Assert.Equal([4, 2, 3], fit.Roles.Single().Players.Select(p => p.PlayerId));
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable_for_a_role_fit()
    {
        _game.GetRoleFitAsync(default, default, default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetRoleFitAsync("GK", true)).Errors.Single());
    }
}
