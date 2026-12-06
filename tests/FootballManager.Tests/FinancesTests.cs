using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FluentResults;
using FootballManager.Api.Mappings;
using FootballManager.Api.Responses.Finances;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Common;
using FootballManager.Domain.Finances;
using FootballManager.Infrastructure.Clients;
using Mapster;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

// The club's finances: the plugin's answer (the values read live in issue #19, FM27 27.1.1, Ituano) through the
// client, the service and the response. The unit of the raw numbers is unconfirmed, so what's checked is that they
// aren't relabelled and that what the game didn't answer stays null.
public class FinancesTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string WithPendingTotals = """
        {"values":{"Club.RemainingWageBudget":681,"Club.RemainingWageBudgetWithText":"18m R$ p/m","Club.OriginalTransferBudget":4335,
        "Club.OverallBalance":294536,"Club.CurrentWageSpending":49291,"Club.CommittedWageSpending":47572,
        "Club.HumanPurchasedTransferBudget":0,"Club.HumanPurchasedWageBudget":0,"Club.LastYearTransferStatsFeesPaid":1101597,
        "Club.CanViewRecruitmentBudgets":true},
        "pending":["Club.FinanceTotalsTransferBudget","Club.FinanceTotalsTransferBudgetRemaining","Club.FinanceTotalsWageBudget"]}
        """;

    static FinancesTests()
    {
        MapsterSetup.Ensure();
    }

    private static (FinancesBridgeClient Client, RouteHandler Handler) Client(Func<string, string> answer)
    {
        var handler = new RouteHandler(answer);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return (new FinancesBridgeClient(bridge), handler);
    }

    [Fact]
    public async Task The_verified_values_map_raw_with_the_games_text_only_where_it_has_one()
    {
        var (client, handler) = Client(_ => WithPendingTotals);

        var finances = await client.GetFinancesAsync();

        Assert.Equal(681, finances.WageBudget.Remaining!.Amount);
        Assert.Equal("18m R$ p/m", finances.WageBudget.Remaining.Display);
        Assert.Equal(4335, finances.TransferBudget.Initial!.Amount);
        Assert.Null(finances.TransferBudget.Initial.Display);
        Assert.Equal(294536, finances.Balance!.Amount);
        Assert.Equal(49291, finances.WageBudget.CurrentSpending!.Amount);
        Assert.Equal(47572, finances.WageBudget.CommittedSpending!.Amount);
        Assert.Equal(1101597, finances.LastYearTransferFeesPaid!.Amount);
        Assert.True(finances.CanViewBudgets);

        // Zero is a real answer (nothing bought), not a missing one.
        Assert.Equal(0, finances.TransferBudget.Purchased!.Amount);
        Assert.Equal(0, finances.WageBudget.Purchased!.Amount);

        Assert.All(handler.Paths, path =>
        {
            Assert.StartsWith("/get?root=Human", path, StringComparison.Ordinal);
            Assert.Contains("contexts=true", path, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task The_totals_the_game_leaves_pending_stay_null_and_are_listed()
    {
        var (client, _) = Client(_ => WithPendingTotals);

        var finances = await client.GetFinancesAsync();

        Assert.Null(finances.TransferBudget.Total);
        Assert.Null(finances.TransferBudget.Remaining);
        Assert.Null(finances.WageBudget.Total);
        Assert.Equal(
            ["Club.FinanceTotalsTransferBudget", "Club.FinanceTotalsTransferBudgetRemaining", "Club.FinanceTotalsWageBudget"],
            finances.Unanswered.Order());
    }

    [Fact]
    public async Task The_totals_are_read_when_the_game_answers_them()
    {
        var (client, _) = Client(_ => """
            {"values":{"Club.FinanceTotalsTransferBudget":5000,"Club.FinanceTotalsTransferBudgetRemaining":3200.5,"Club.FinanceTotalsWageBudget":50000}}
            """);

        var finances = await client.GetFinancesAsync();

        Assert.Equal(5000, finances.TransferBudget.Total!.Amount);
        Assert.Equal(3200.5m, finances.TransferBudget.Remaining!.Amount);
        Assert.Equal(50000, finances.WageBudget.Total!.Amount);
        Assert.Null(finances.CanViewBudgets);
        Assert.Empty(finances.Unanswered);
    }

    [Fact]
    public async Task A_value_the_game_rejects_or_leaves_out_is_null_and_listed()
    {
        var (client, _) = Client(_ => """
            {"values":{"Club.OverallBalance":10},"pending":["Club.RemainingWageBudget"],"errors":{"Club.FinanceTotalsWageBudget":"no such property"}}
            """);

        var finances = await client.GetFinancesAsync();

        Assert.Null(finances.WageBudget.Remaining);
        Assert.Null(finances.TransferBudget.Initial);
        Assert.Equal(10, finances.Balance!.Amount);
        Assert.Contains("Club.RemainingWageBudget", finances.Unanswered);
        Assert.Contains("Club.FinanceTotalsWageBudget", finances.Unanswered);
    }

    [Fact]
    public async Task A_closed_game_is_unavailable()
    {
        var game = Substitute.For<IFinancesGameClient>();
        game.GetFinancesAsync(default).ThrowsAsyncForAnyArgs(new GameUnavailableException("closed"));

        var result = await new FinancesService(game).GetFinancesAsync();

        Assert.IsType<GameUnavailableError>(result.Errors.Single());
    }

    [Fact]
    public async Task A_hidden_budget_blanks_only_the_budgets_and_says_why()
    {
        var game = Substitute.For<IFinancesGameClient>();
        game.GetFinancesAsync(default).ReturnsForAnyArgs(new ClubFinances
        {
            CanViewBudgets = false,
            Balance = new MoneyValue { Amount = 1 },
            LastYearTransferFeesPaid = new MoneyValue { Amount = 5 },
            TransferBudget = new TransferBudget { Initial = new MoneyValue { Amount = 2 } },
            WageBudget = new WageBudget
            {
                Remaining = new MoneyValue { Amount = 3 },
                Total = new MoneyValue { Amount = 4 },
                CurrentSpending = new MoneyValue { Amount = 6 }
            }
        });

        var finances = (await new FinancesService(game).GetFinancesAsync()).Value;

        Assert.Null(finances.TransferBudget.Initial);
        Assert.Null(finances.WageBudget.Remaining);
        Assert.Null(finances.WageBudget.Total);
        Assert.Equal(1, finances.Balance!.Amount);
        Assert.Equal(5, finances.LastYearTransferFeesPaid!.Amount);
        Assert.Equal(6, finances.WageBudget.CurrentSpending!.Amount);
        Assert.Contains(finances.Warnings, warning => warning.Contains("canViewBudgets", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unanswered_permission_is_treated_as_visible()
    {
        var game = Substitute.For<IFinancesGameClient>();
        game.GetFinancesAsync(default).ReturnsForAnyArgs(new ClubFinances
        {
            CanViewBudgets = null,
            TransferBudget = new TransferBudget { Initial = new MoneyValue { Amount = 2 }, Remaining = new MoneyValue { Amount = 1 } }
        });

        var finances = (await new FinancesService(game).GetFinancesAsync()).Value;

        Assert.Equal(2, finances.TransferBudget.Initial!.Amount);
        Assert.Empty(finances.Warnings);
    }

    [Fact]
    public async Task A_missing_remaining_budget_gives_one_warning_and_the_rest_are_named()
    {
        var game = Substitute.For<IFinancesGameClient>();
        game.GetFinancesAsync(default).ReturnsForAnyArgs(new ClubFinances
        {
            CanViewBudgets = true,
            TransferBudget = new TransferBudget { Initial = new MoneyValue { Amount = 4335 } },
            Unanswered = ["Club.FinanceTotalsTransferBudgetRemaining", "Club.FinanceTotalsWageBudget"]
        });

        var finances = (await new FinancesService(game).GetFinancesAsync()).Value;

        Assert.Equal(2, finances.Warnings.Count);
        Assert.Single(finances.Warnings, warning => warning.Contains("don't work it out", StringComparison.Ordinal));
        Assert.Single(finances.Warnings, warning => warning.Contains("total wage budget", StringComparison.Ordinal));
        Assert.DoesNotContain(finances.Warnings, warning => warning.Contains("Club.FinanceTotalsTransferBudgetRemaining", StringComparison.Ordinal));
    }

    [Fact]
    public void The_response_carries_the_raw_unit_note_and_the_amounts_untouched()
    {
        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);
        var finances = new ClubFinances
        {
            CanViewBudgets = true,
            WageBudget = new WageBudget { Remaining = new MoneyValue { Amount = 681, Display = "18m R$ p/m" } },
            Warnings = ["careful"]
        };

        var response = finances.Adapt<ClubFinancesResponse>(config);

        Assert.Contains("pounds sterling", response.RawUnit, StringComparison.Ordinal);
        Assert.Equal(681, response.WageBudget.Remaining!.Amount);
        Assert.Equal("18m R$ p/m", response.WageBudget.Remaining.Display);
        Assert.Null(response.TransferBudget.Remaining);
        Assert.Null(response.Balance);
        Assert.Equal(["careful"], response.Warnings);
    }

    [Fact]
    public async Task The_endpoint_answers_the_finances_and_a_closed_game_is_a_503()
    {
        var service = Substitute.For<IFinancesService>();
        service.GetFinancesAsync(default).ReturnsForAnyArgs(
            Result.Ok(new ClubFinances { TransferBudget = new TransferBudget { Initial = new MoneyValue { Amount = 4335 } } }),
            Result.Fail<ClubFinances>(new GameUnavailableError("closed")));

        using var custom = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(service)));
        using var client = custom.CreateClient();

        var body = await client.GetFromJsonAsync<JsonNode>("/api/v1/club/finances");
        Assert.Equal(4335, body!["transferBudget"]!["initial"]!["amount"]!.GetValue<decimal>());
        Assert.Null(body["balance"]);
        Assert.NotNull(body["rawUnit"]);

        using var closed = await client.GetAsync("/api/v1/club/finances");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, closed.StatusCode);
    }
}
