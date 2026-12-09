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

// The club's finances: the plugin's answer (the values read live in issue #19, FM27 27.1.1, Real Vilanova; dates are the save's in-game ones) through the
// client, the service and the response. The unit of the raw numbers is unconfirmed, so what's checked is that they
// aren't relabelled and that what the game didn't answer stays null.
public class FinancesTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    // Read live (in-game date 2028-07-17, Real Vilanova): TransferBudget 0 (the history of the remaining budget ends at 0), WageBudget 49972 =
    // current spending 50272 + remaining -300 ("R$-8m p/m"). The FinanceTotals* paths stay pending.
    private const string Live = """
        {"values":{"Club.RemainingWageBudget":-300,"Club.RemainingWageBudgetWithText":"R$-8m p/m","Club.OriginalTransferBudget":4335,
        "Club.OverallBalance":304584,"Club.CurrentWageSpending":50272,"Club.CommittedWageSpending":48553,
        "Club.HumanPurchasedTransferBudget":0,"Club.HumanPurchasedWageBudget":0,"Club.LastYearTransferStatsFeesPaid":1101597,
        "Club.CanViewRecruitmentBudgets":true,"Club.TransferBudget":0,"Club.WageBudget":49972}}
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
        var (client, handler) = Client(_ => Live);

        var finances = await client.GetFinancesAsync();

        Assert.Equal(-300, finances.WageBudget.Remaining!.Amount);
        Assert.Equal("R$-8m p/m", finances.WageBudget.Remaining.Display);
        Assert.Equal(4335, finances.TransferBudget.Initial!.Amount);
        Assert.Null(finances.TransferBudget.Initial.Display);
        Assert.Equal(304584, finances.Balance!.Amount);
        Assert.Equal(50272, finances.WageBudget.CurrentSpending!.Amount);
        Assert.Equal(48553, finances.WageBudget.CommittedSpending!.Amount);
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
    public async Task The_remaining_transfer_budget_and_total_wage_budget_are_read_and_zero_is_an_answer()
    {
        var (client, handler) = Client(_ => Live);

        var finances = await client.GetFinancesAsync();

        Assert.Equal(0, finances.TransferBudget.Remaining!.Amount);
        Assert.Equal(49972, finances.WageBudget.Total!.Amount);
        Assert.Equal(finances.WageBudget.Total.Amount, finances.WageBudget.CurrentSpending!.Amount + finances.WageBudget.Remaining!.Amount);
        Assert.Empty(finances.Unanswered);
        var asked = handler.Paths.SelectMany(path => Uri.UnescapeDataString(path).Split("props=")[1].Split('&')[0].Split(',')).ToHashSet();
        Assert.True(asked.SetEquals(
            [
                "Club.RemainingWageBudget", "Club.RemainingWageBudgetWithText", "Club.OriginalTransferBudget", "Club.OverallBalance",
                "Club.CurrentWageSpending", "Club.CommittedWageSpending", "Club.HumanPurchasedTransferBudget",
                "Club.HumanPurchasedWageBudget", "Club.LastYearTransferStatsFeesPaid", "Club.CanViewRecruitmentBudgets",
                "Club.TransferBudget", "Club.WageBudget"
            ]));
    }

    [Fact]
    public async Task A_value_the_game_rejects_or_leaves_out_is_null_and_listed()
    {
        var (client, _) = Client(_ => """
            {"values":{"Club.OverallBalance":10},"pending":["Club.RemainingWageBudget"],"errors":{"Club.WageBudget":"no such property"}}
            """);

        var finances = await client.GetFinancesAsync();

        Assert.Null(finances.WageBudget.Remaining);
        Assert.Null(finances.TransferBudget.Initial);
        Assert.Equal(10, finances.Balance!.Amount);
        Assert.Contains("Club.RemainingWageBudget", finances.Unanswered);
        Assert.Contains("Club.WageBudget", finances.Unanswered);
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
        Assert.Single(finances.Warnings, warning => warning.Contains("not yet confirmed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_missing_remaining_budget_gives_one_warning_and_the_rest_are_named()
    {
        var game = Substitute.For<IFinancesGameClient>();
        game.GetFinancesAsync(default).ReturnsForAnyArgs(new ClubFinances
        {
            CanViewBudgets = true,
            TransferBudget = new TransferBudget { Initial = new MoneyValue { Amount = 4335 } },
            Unanswered = ["Club.TransferBudget", "Club.WageBudget"]
        });

        var finances = (await new FinancesService(game).GetFinancesAsync()).Value;

        Assert.Equal(2, finances.Warnings.Count);
        Assert.Single(finances.Warnings, warning => warning.Contains("don't work it out", StringComparison.Ordinal));
        Assert.Single(finances.Warnings, warning => warning.Contains("total wage budget", StringComparison.Ordinal));
        Assert.DoesNotContain(finances.Warnings, warning => warning.Contains("Club.TransferBudget", StringComparison.Ordinal));
    }

    [Fact]
    public void The_response_carries_the_raw_unit_note_and_the_amounts_untouched()
    {
        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);
        var finances = new ClubFinances
        {
            CanViewBudgets = true,
            WageBudget = new WageBudget { Remaining = new MoneyValue { Amount = -300, Display = "R$-8m p/m" } },
            Warnings = ["careful"]
        };

        var response = finances.Adapt<ClubFinancesResponse>(config);

        Assert.Contains("pounds sterling", response.RawUnit, StringComparison.Ordinal);
        Assert.Equal(-300, response.WageBudget.Remaining!.Amount);
        Assert.Equal("R$-8m p/m", response.WageBudget.Remaining.Display);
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
