using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FluentResults;
using FootballManager.Api.Mappings;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.History;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

public class PlayerHistoryServiceTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly IPlayerHistoryGameClient _game = Substitute.For<IPlayerHistoryGameClient>();

    static PlayerHistoryServiceTests()
    {
        MapsterSetup.Ensure();
    }

    private PlayerHistoryService Service(params PlayerSeasonEntry[] seasons)
    {
        _game.GetHistoryAsync(default!, default, default, default).ReturnsForAnyArgs(new PlayerHistoryReport
        {
            Players = [new PlayerHistory { PlayerId = 1, Name = "A", Seasons = [.. seasons] }]
        });

        return new PlayerHistoryService(_game);
    }

    private static PlayerSeasonEntry Entry(string year, int? appearances, double? rating, string club = "X")
    {
        return new PlayerSeasonEntry { Year = year, Club = club, League = new PlayerSeasonLine { Appearances = appearances, AverageRating = rating } };
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public async Task The_players_asked_for_run_from_one_to_ten(int count)
    {
        var result = await Service().GetHistoryAsync(Enumerable.Range(1, count).ToList());

        Assert.Equal("players", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
        await _game.DidNotReceiveWithAnyArgs().GetHistoryAsync(default!, default, default, default);
    }

    [Fact]
    public async Task No_players_at_all_is_refused()
    {
        Assert.True((await Service().GetHistoryAsync(null)).IsFailed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(PlayerHistoryService.MaxSeasons + 1)]
    public async Task The_seasons_outside_one_to_ten_are_refused(int seasons)
    {
        var result = await Service().GetHistoryAsync([1], seasons);

        Assert.Equal("seasons", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
    }

    [Fact]
    public async Task Three_seasons_in_the_league_alone_are_asked_for_when_nothing_else_is_said_and_repeated_ids_count_once()
    {
        await Service().GetHistoryAsync([5, 5, 6]);

        await _game.Received(1).GetHistoryAsync(
            Arg.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 5, 6 })), PlayerHistoryService.DefaultSeasons, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_seasons_and_league_only_asked_for_reach_the_game()
    {
        await Service().GetHistoryAsync([5], PlayerHistoryService.MaxSeasons, leagueOnly: false);

        await _game.Received(1).GetHistoryAsync(Arg.Any<IReadOnlyCollection<int>>(), PlayerHistoryService.MaxSeasons, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_rating_is_weighted_by_appearances_and_a_season_without_matches_does_not_count()
    {
        var service = Service(Entry("2028", 30, 7.0), Entry("2027", 10, 6.0), Entry("2026", 0, null), Entry("2025", 20, 0));

        var player = (await service.GetHistoryAsync([1])).Value.Players[0];

        // (30 * 7 + 10 * 6) / 40
        Assert.Equal(6.75, player.WeightedAverageRating);
    }

    [Fact]
    public async Task No_season_with_a_rating_gives_no_weighted_rating_and_no_trend()
    {
        var player = (await Service(Entry("2028", 0, null)).GetHistoryAsync([1])).Value.Players[0];

        Assert.Null(player.WeightedAverageRating);
        Assert.Null(player.RatingTrend);
    }

    [Theory]
    [InlineData(7.3, 7.0, "up")]
    [InlineData(7.1, 7.0, "up")]
    [InlineData(6.6, 7.0, "down")]
    [InlineData(7.05, 7.0, "steady")]
    public async Task The_trend_compares_the_newest_season_with_the_older_ones(double newest, double older, string trend)
    {
        var service = Service(Entry("2028", 20, newest), Entry("2027", 15, older), Entry("2026", 15, older));

        Assert.Equal(trend, (await service.GetHistoryAsync([1])).Value.Players[0].RatingTrend);
    }

    [Fact]
    public async Task A_year_at_two_clubs_is_one_year_for_the_trend_and_a_single_year_has_none()
    {
        var split = Service(Entry("2028", 10, 7.5, "A"), Entry("2028", 10, 6.5, "B"));
        Assert.Null((await split.GetHistoryAsync([1])).Value.Players[0].RatingTrend);

        var moved = Service(Entry("2028", 10, 7.5, "A"), Entry("2028", 10, 7.5, "B"), Entry("2027", 20, 6.5));
        Assert.Equal("up", (await moved.GetHistoryAsync([1])).Value.Players[0].RatingTrend);
    }

    [Fact]
    public async Task A_newest_season_with_few_games_or_none_gives_no_trend_and_does_not_pass_it_to_the_season_before()
    {
        var few = Service(Entry("2028", 4, 8.0), Entry("2027", 30, 7.0));
        Assert.Null((await few.GetHistoryAsync([1])).Value.Players[0].RatingTrend);

        var none = Service(Entry("2028", 0, null), Entry("2027", 30, 7.5), Entry("2026", 30, 7.0));
        Assert.Null((await none.GetHistoryAsync([1])).Value.Players[0].RatingTrend);

        var enough = Service(Entry("2028", 5, 8.0), Entry("2027", 30, 7.0));
        Assert.Equal("up", (await enough.GetHistoryAsync([1])).Value.Players[0].RatingTrend);
    }

    [Fact]
    public async Task A_game_that_is_down_is_unavailable_and_one_that_refuses_is_a_validation_error()
    {
        var service = Service();
        _game.GetHistoryAsync(default!, default, default, default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));
        Assert.IsType<GameUnavailableError>((await service.GetHistoryAsync([1])).Errors.Single());

        _game.GetHistoryAsync(default!, default, default, default).ThrowsAsyncForAnyArgs(new GameRejectedException("no"));
        Assert.Equal("game", Assert.IsType<ValidationError>((await service.GetHistoryAsync([1])).Errors.Single()).PropertyName);
    }

    [Fact]
    public async Task The_endpoint_answers_figures_rounded_with_what_is_missing_left_out_and_asks_for_three_seasons()
    {
        var service = Substitute.For<IPlayerHistoryService>();
        service.GetHistoryAsync(default, default, default, default).ReturnsForAnyArgs(
            Result.Ok(new PlayerHistoryReport
            {
                Players =
                [
                    new PlayerHistory
                    {
                        PlayerId = 7,
                        Name = "Hugo Brandt",
                        SeasonsAvailable = 4,
                        WeightedAverageRating = 7.0612,
                        Career = new PlayerCareerTotals { LeagueAppearances = 39, LeagueAverageRating = 7.062068939208984 },
                        Seasons =
                        [
                            new PlayerSeasonEntry
                            {
                                Year = "2027", Club = "Maringá", Division = "Série C", Transfer = "Empréstimo - 8,5m R$",
                                TransferFee = new FootballManager.Domain.Common.MoneyValue { Amount = 1370, Display = "Empréstimo - 8,5m R$" },
                                League = new PlayerSeasonLine { Type = "Liga", Appearances = 0 }
                            },
                            new PlayerSeasonEntry
                            {
                                Year = "2028", Club = "Real Vilanova",
                                League = new PlayerSeasonLine { Type = "Liga", Appearances = 13, AverageRating = 7.240000247955322 }
                            }
                        ]
                    }
                ],
                NotFound = [9]
            }),
            Result.Fail<PlayerHistoryReport>(new ValidationError("players", ["Give 1 to 10 player ids."])));

        using var custom = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(service)));
        using var client = custom.CreateClient();

        var body = await client.GetFromJsonAsync<JsonNode>("/api/v1/playerhistory?players=7&players=9");
        var player = body!["players"]![0]!;

        Assert.Equal("Hugo Brandt", player["name"]!.GetValue<string>());
        Assert.Equal(7.06, player["weightedAverageRating"]!.GetValue<double>());
        Assert.Equal(7.06, player["career"]!["leagueAverageRating"]!.GetValue<double>());
        Assert.Equal(7.24, player["seasons"]![1]!["league"]!["averageRating"]!.GetValue<double>());
        Assert.Equal(0, player["seasons"]![0]!["league"]!["appearances"]!.GetValue<int>());
        Assert.Null(player["seasons"]![0]!["league"]!["goals"]);
        Assert.Equal(1370m, player["seasons"]![0]!["transferFee"]!["amount"]!.GetValue<decimal>());
        Assert.Equal("Empréstimo - 8,5m R$", player["seasons"]![0]!["transferFee"]!["display"]!.GetValue<string>());
        Assert.Null(player["seasons"]![1]!["transferFee"]);
        Assert.Contains("pounds sterling", body["rawUnit"]!.GetValue<string>());
        Assert.Null(player["seasons"]![0]!["competitions"]);
        Assert.Null(player["hidden"]);
        Assert.Equal(9, body["notFound"]![0]!.GetValue<int>());
        Assert.Null(body["warnings"]);

        await service.Received(1).GetHistoryAsync(Arg.Is<IReadOnlyList<int>>(ids => ids.SequenceEqual(new[] { 7, 9 })), null, true, Arg.Any<CancellationToken>());

        using var refused = await client.GetAsync("/api/v1/playerhistory?leagueOnly=false&seasons=2");
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        await service.Received(1).GetHistoryAsync(Arg.Any<IReadOnlyList<int>>(), 2, false, Arg.Any<CancellationToken>());
    }
}
