using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FootballManager.Api.Responses.Finances;
using FootballManager.Domain.Common;
using FootballManager.Domain.Finances;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos.Finances;
using FootballManager.Infrastructure.Mappings;
using Mapster;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// get_finances' includeDetails (port of upstream f40520b): the finance screens as a French game sent them for Caernarfon Town (amounts in
// pounds, wages per week, the game's own texts in euros), and the reads as the plugin answers them (a session's first read mostly pending).
public class FinanceDetailsTests
{
    static FinanceDetailsTests()
    {
        // The answer is adapted to Api responses, so the Api maps (with the Infrastructure ones) must be registered: without
        // them a run of this class alone adapts with Mapster's defaults and keeps empty lists as empty lists (#244).
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
    }

    private const string Pending = """{ "values": { "TransferExpenditureThisSeason": 1759 }, "pending": ["TotalIncomeThisSeason"] }""";
    private const string Answered = """{ "values": { "TotalIncomeThisSeason": 63528, "TotalExpenditureThisSeason": 60912, "TotalDebt": 0 } }""";
    private const string NoClauses = """{ "count": 0, "items": [] }""";

    private const string Clauses = """
        { "count": 2, "items": [
          { "values": { "Person.UniqueId": 1, "Person.Name": "Maximilian Beier", "TransferPersonClauses": [
            { "ClauseDescriptionTitle": "Versements", "ClauseValueString": "8,87M € (tous les 6 mois)",
              "ClauseNumberPaymentsLeft": 2, "ClauseNumberMonthsLeft": 12, "HumanIsBuying": true,
              "ClauseDescriptionString": "Versements deux fois par an jusqu'en juillet 2031.\n\nProchain versement : janvier 2031" } ] } },
          { "values": { "Person.UniqueId": 2, "Person.Name": "Ethan Ampadu", "TransferPersonClauses": [
            { "ClauseDescriptionTitle": "Versements", "ClauseValueString": "58,5K € (tous les 12 mois)",
              "ClauseNumberPaymentsLeft": 1, "ClauseNumberMonthsLeft": 12, "HumanIsBuying": false },
            { "ClauseDescriptionTitle": "Clause de revente", "ClauseValueString": "15 %",
              "ClauseNumberPaymentsLeft": 0, "ClauseNumberMonthsLeft": 0, "HumanIsBuying": false } ] } } ] }
        """;

    [Fact]
    public async Task A_first_read_left_pending_is_read_again()
    {
        var game = new QueuedHandler([Pending, Answered], [NoClauses]);
        var finances = new ClubFinances();

        await Client(game).AddDetailsAsync(finances);

        Assert.Equal((2, 1), (game.RecordReads, game.ListReads));
        Assert.Equal(63528, finances.ThisSeason!.Income!.Amount);
        Assert.Empty(finances.Unanswered);
    }

    [Fact]
    public async Task A_first_read_fully_answered_is_enough_and_what_stays_pending_is_listed()
    {
        var answered = new QueuedHandler([Answered], [NoClauses]);
        await Client(answered).AddDetailsAsync(new ClubFinances());
        Assert.Equal((1, 1), (answered.RecordReads, answered.ListReads));

        var stuck = new QueuedHandler([Pending], [NoClauses]);
        var finances = new ClubFinances();
        await Client(stuck).AddDetailsAsync(finances);

        Assert.Equal(2, stuck.RecordReads);
        Assert.Equal(["TotalIncomeThisSeason"], finances.Unanswered);
    }

    [Fact]
    public async Task The_details_are_read_on_the_club_with_the_managers_contexts_and_the_budget_read_is_untouched()
    {
        var game = new RouteHandler(path => path.Contains("list=") ? NoClauses : Answered);

        await Client(game).AddDetailsAsync(new ClubFinances());

        var record = Uri.UnescapeDataString(game.Paths.First(path => !path.Contains("list=")));
        Assert.Contains("base=Club", record);
        Assert.Contains("contexts=true", record);
        Assert.Contains("TotalIncomeThisSeason", record);
        Assert.DoesNotContain("Club.OverallBalance", record);
    }

    [Fact]
    public async Task Instalments_go_with_the_debts_and_the_other_clauses_apart()
    {
        var finances = new ClubFinances();

        await Client(new QueuedHandler([Answered], [Clauses])).AddDetailsAsync(finances);

        var instalments = finances.Debts!.Instalments;
        Assert.Equal(["Maximilian Beier", "Ethan Ampadu"], instalments.Select(clause => clause.Player));
        Assert.Equal((2, true), (instalments[0].PaymentsLeft!.Value, instalments[0].IsPaidByClub));
        Assert.False(instalments[1].IsPaidByClub);
        Assert.Equal("Versements deux fois par an jusqu'en juillet 2031. Prochain versement : janvier 2031", instalments[0].Details);
        var sellOn = Assert.Single(finances.TransferClauses);
        Assert.Equal(("Clause de revente", "15 %", 2), (sellOn.Kind, sellOn.Value, sellOn.PlayerId!.Value));
        Assert.Null(sellOn.PaymentsLeft);
    }

    [Fact]
    public async Task A_clause_the_game_holds_twice_is_given_once_and_clauses_the_manager_cant_see_are_left_out()
    {
        const string twice = """
            { "count": 1, "items": [ { "values": { "Person.UniqueId": 9, "Person.Name": "Andrew Pennie", "TransferPersonClauses": [
              { "ClauseDescriptionTitle": "Clause de revente", "ClauseValueString": "30 %", "HumanIsBuying": true },
              { "ClauseDescriptionTitle": "Clause de revente", "ClauseValueString": "30 %", "HumanIsBuying": true } ] } } ] }
            """;
        var once = new ClubFinances();
        await Client(new QueuedHandler([Answered], [twice])).AddDetailsAsync(once);
        Assert.Equal("30 %", Assert.Single(once.TransferClauses).Value);

        var hidden = new ClubFinances();
        await Client(new QueuedHandler(["""{ "values": { "TotalDebt": 0, "CanViewTransferClauses": false } }"""], [Clauses])).AddDetailsAsync(hidden);
        Assert.Empty(hidden.TransferClauses);
        Assert.Empty(hidden.Debts!.Instalments);
    }

    [Fact]
    public async Task Two_clauses_with_their_own_game_numbers_are_two_even_when_they_read_the_same()
    {
        const string two = """
            { "count": 1, "items": [ { "values": { "Person.UniqueId": 9, "Person.Name": "Patryck", "TransferPersonClauses": [
              { "ID": 5, "ClauseDescriptionTitle": "Sell-on", "ClauseValueString": "20%", "HumanIsBuying": true },
              { "ID": 6, "ClauseDescriptionTitle": "Sell-on", "ClauseValueString": "20%", "HumanIsBuying": true } ] } } ] }
            """;
        var finances = new ClubFinances();
        await Client(new QueuedHandler([Answered], [two])).AddDetailsAsync(finances);

        Assert.Equal(2, finances.TransferClauses.Count);
    }

    [Fact]
    public void Percentages_of_the_lines_are_rounded_to_one_decimal()
    {
        var lines = FinanceRows.Lines([new BridgeFinanceLineDto { Name = "Tickets", PropertyValue = 10, Percentage = 12.3456m, MonthToMonthPercentage = -3.049m }]);

        Assert.Equal(12.3m, lines[0].Percentage);
        Assert.Equal(-3.0m, lines[0].MonthOnMonthChange);
    }

    [Fact]
    public void Amounts_stay_raw_with_the_games_text_and_only_lines_with_money_are_kept_largest_first()
    {
        var finances = Read(Caernarfon());

        Assert.Equal(63528, finances.ThisSeason!.Income!.Amount);
        Assert.Equal(2616, finances.ThisSeason.ProfitLoss!.Amount);
        Assert.Equal(["Collecte de fonds", "Abonnements"], finances.ThisSeason.IncomeLines.Select(line => line.Name));
        Assert.Equal("29,04K €", finances.ThisSeason.IncomeLines[0].Amount!.Display);
        Assert.Equal(24946, finances.ThisSeason.IncomeLines[0].Amount!.Amount);
        Assert.Equal(-48423, finances.LastSeason!.ProfitLoss!.Amount);
        Assert.Empty(finances.LastSeason.IncomeLines);
        Assert.Equal(10483, finances.TransferSpendingThisSeason!.Amount);
    }

    [Fact]
    public void The_debts_screens_summary_row_without_dates_is_no_loan()
    {
        var loan = Assert.Single(Read(Caernarfon()).Debts!.Loans);

        Assert.Equal(("Emprunt bancaire", "11,94K €", "417 €"), (loan.Title, loan.Remaining!.Display, loan.MonthlyRepayment!.Display));
        Assert.Equal(("2028-01-12", "2033-01-10"), (loan.StartDate, loan.EndDate));
    }

    [Fact]
    public void The_wages_screens_row_of_every_status_and_statuses_without_players_are_left_out_and_the_budget_gets_the_games_text()
    {
        var finances = Read(Caernarfon());
        var wages = finances.WageBudget;

        Assert.Equal(["Joueur Vedette", "Joueur important"], wages.BySquadStatus.Select(status => status.SquadStatus));
        Assert.Equal("950 €", wages.BySquadStatus[0].AdvisedMaximum!.Display);
        Assert.Equal(256, wages.BySquadStatus[0].Total!.Amount);
        Assert.Equal(109.7, wages.UsedPercentage);
        Assert.Equal("Pas encore annoncé", wages.NextSeasonBudget!.Display);
        Assert.Equal((4077m, "20 566 € par mois"), (wages.CurrentSpending!.Amount, wages.CurrentSpending.Display));
        Assert.Equal("18 744 € p/m", wages.Total!.Display);
        Assert.Equal(3716, wages.Total.Amount);
    }

    [Fact]
    public void A_squad_with_every_player_on_one_status_keeps_that_status()
    {
        var details = Caernarfon();
        details.WagesScreen!.PlayerTypeWageData = [Status("Jeune joueur", 22, 100, "250 €"), Status("Général", 22, 100, "0 €")];

        Assert.Equal(["Jeune joueur"], Read(details).WageBudget.BySquadStatus.Select(status => status.SquadStatus));
    }

    [Fact]
    public void The_projections_are_named_by_season()
    {
        var projections = Read(Caernarfon()).Projections;

        Assert.Equal(["2030/31", "2031/32"], projections.Select(projection => projection.Season));
        Assert.Equal((-367514m, -181259m), (projections[0].Balance!.Amount, projections[0].ProfitLoss!.Amount));
    }

    [Fact]
    public void A_screen_the_manager_cant_see_is_left_out_and_an_unanswered_flag_hides_nothing()
    {
        var details = Caernarfon();
        details.CanViewWages = false;
        details.CanViewDebts = false;
        details.CanViewIncome = false;
        details.CanViewReport = null;

        var read = Read(details);

        Assert.Null(read.Debts);
        Assert.Null(read.WageBudget.UsedPercentage);
        Assert.Empty(read.WageBudget.BySquadStatus);
        Assert.Empty(read.ThisSeason!.IncomeLines);
        Assert.NotEmpty(read.ThisSeason.ExpenditureLines);

        details.CanViewReport = false;
        Assert.Null(Read(details).ThisSeason);
    }

    [Fact]
    public async Task Hidden_budgets_keep_the_details_and_still_warn_about_what_the_details_left_unanswered()
    {
        var game = Substitute.For<FootballManager.Application.Interfaces.IFinancesGameClient>();
        game.GetFinancesAsync(default).ReturnsForAnyArgs(new ClubFinances { CanViewBudgets = false, Unanswered = ["TotalIncomeThisSeason"] });
        game.When(g => g.AddDetailsAsync(Arg.Any<ClubFinances>(), Arg.Any<CancellationToken>())).Do(call =>
            call.Arg<ClubFinances>().WageBudget = new WageBudget { UsedPercentage = 101.5 });

        var finances = (await new FootballManager.Application.Services.FinancesService(game).GetFinancesAsync(true)).Value;

        Assert.Equal(101.5, finances.WageBudget.UsedPercentage);
        Assert.Contains(finances.Warnings, w => w.Contains("TotalIncomeThisSeason"));
    }

    [Fact]
    public void The_answer_leaves_out_empty_lists_and_keeps_the_money_shape()
    {
        var details = Caernarfon();
        details.Loans = [];

        var response = Read(details).Adapt<ClubFinancesResponse>();

        Assert.Null(response.Debts!.Loans);
        Assert.Null(response.LastSeason!.IncomeLines);
        Assert.Null(response.TransferClauses);
        Assert.Null(response.WageBudget.BySquadStatus![0].IsOverWages);
        Assert.Equal("29,04K €", response.ThisSeason!.IncomeLines![0].Amount!.Display);
        Assert.NotEmpty(response.RawUnit);
    }

    private static ClubFinances Read(BridgeFinanceDetailsDto details)
    {
        // As the budget read leaves them: the wage figures as numbers.
        var finances = new ClubFinances
        {
            WageBudget = new WageBudget
            {
                Total = new MoneyValue { Amount = 3716 },
                CurrentSpending = new MoneyValue { Amount = 4077 }
            }
        };
        FinanceRows.AddDetails(finances, details, []);
        return finances;
    }

    private static BridgeFinanceDetailsDto Caernarfon()
    {
        return new BridgeFinanceDetailsDto
        {
            CanViewReport = true,
            CanViewIncome = true,
            CanViewExpenditure = true,
            CanViewWages = true,
            CanViewDebts = true,
            CanViewProjections = true,
            TransferSpending = 10483,
            WagesScreen = new BridgeWagesScreenDto
            {
                CurrentWageBudgetValueWithText = "18 744 € p/m",
                CurrentWageTotalValueWithText = "20 566 € par mois",
                NextSeasonWageBudgetValueWithText = "Pas encore annoncé",
                WageBudgetPercentage = 109.71,
                PlayerTypeWageData =
                [
                    Status("Joueur Vedette", 1, 256, "950 €"),
                    Status("Joueur important", 5, 1163, "825 €"),
                    Status("Super-sub", 0, 0, "330 €"),
                    Status("Général", 6, 1419, "0 €")
                ]
            },
            IncomeThisSeason = 63528,
            ExpenditureThisSeason = 60912,
            IncomeLines =
            [
                Line("Abonnements", 13056, "15,19K €"),
                Line("Joueurs vendus", 0, "0 €"),
                Line("Collecte de fonds", 24946, "29,04K €")
            ],
            ExpenditureLines = [Line("Salaires joueurs", 21434, "24,95K €")],
            IncomeLastSeason = 338748,
            ExpenditureLastSeason = 387171,
            TotalDebt = 183896,
            NetDebt = 183896,
            TransferDebt = 0,
            Loans =
            [
                Loan("Emprunt bancaire", "2028-01-12", "2033-01-10", dated: true),
                Loan("Général", "1900-01-01", "1900-01-01", dated: false)
            ],
            BalanceProjection = Projection(-367514, -557836),
            ProfitLossProjection = Projection(-181259, -190322)
        };
    }

    private static BridgeSquadStatusWagesDto Status(string name, int players, long weekly, string advised)
    {
        return new BridgeSquadStatusWagesDto { Name = name, Quantity = players, TotalBasicWageValue = weekly, AdvisedMaxBasicWage = advised };
    }

    private static BridgeFinanceLineDto Line(string name, long pounds, string text)
    {
        return new BridgeFinanceLineDto { Name = name, PropertyValue = pounds, DisplayValue = text };
    }

    private static BridgeLoanDto Loan(string title, string start, string end, bool dated)
    {
        return new BridgeLoanDto
        {
            Title = title,
            PropertyValue = 20542,
            OriginalDebt = "23,91K €",
            RemainingDebt = "11,94K €",
            PayablePerMonth = "417 €",
            StartDate = start,
            EndDate = end,
            HasStartDate = dated,
            HasEndDate = dated
        };
    }

    // Two seasons are enough to show the order; the game gives three.
    private static BridgeProjectionDto Projection(long thisSeason, long nextSeason)
    {
        return new BridgeProjectionDto
        {
            ProjectionEndOfSeasonOne = new BridgeProjectionPointDto { PropertyValue = thisSeason, ThisSeason = "2030/31" },
            ProjectionEndOfSeasonTwo = new BridgeProjectionPointDto { PropertyValue = nextSeason, ThisSeason = "2031/32" }
        };
    }

    private static FinancesBridgeClient Client(HttpMessageHandler game)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        return new FinancesBridgeClient(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));
    }

    // Answers the record reads with the next of the given records and the list reads ("list=") with the next of the given lists, the last one
    // again once they run out: a game whose answers change between reads.
    private sealed class QueuedHandler(string[] records, string[] lists) : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<bool, int> _answered = new();

        public int RecordReads => _answered.GetValueOrDefault(false);
        public int ListReads => _answered.GetValueOrDefault(true);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var isList = request.RequestUri?.Query.Contains("list=", StringComparison.Ordinal) == true;
            var answers = isList ? lists : records;
            var index = _answered.AddOrUpdate(isList, 1, (_, count) => count + 1) - 1;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(answers[Math.Min(index, answers.Length - 1)], Encoding.UTF8, "application/json")
            });
        }
    }
}
