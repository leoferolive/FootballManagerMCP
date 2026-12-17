using FootballManager.Api.Responses.Players;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Constants;
using Mapster;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// What includeContracts adds in get_squad (port of upstream e66d044): start date, bonuses and clauses, squad status, and the loan's terms in loanedOut.
public class SquadContractDetailsTests
{
    static SquadContractDetailsTests()
    {
        // Adapted to Api responses: the Api maps (with the Infrastructure ones) must be registered, or a run of this class alone
        // adapts with Mapster's defaults and keeps empty lists as empty lists (#244).
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
    }

    // The shapes the game sends for a squad player's contract (bonuses and clauses as {List: [...]} like the renewal read; a part not set as "-" with sort value 0).
    private const string SquadRow = """
        {"count":1,"items":[{"source":{"$ref":"Person","index":1},"values":{"UniqueId":7,"Name":"Dylan",
          "FullContract.StartDate":"2029-12-30","FullContract.EndDate":"2031-06-30","FullContract.HasEndDate":true,
          "FullContract.ContractBonuses":{"List":[{"AddOnNameString":"Bonus de golo","AddOnValueString":"160 EUR","AddOnAdditionalInfoString":"","IsDisabled":false}]},
          "FullContract.ContractClauses":{"List":[
            {"AddOnNameString":"Clausula de rescisao","AddOnValueString":"156M EUR","AddOnAdditionalInfoString":"","IsDisabled":false},
            {"AddOnNameString":"Bonus de golos (epoca)","AddOnValueString":"2,5K EUR","AddOnAdditionalInfoString":"2 500 EUR apos 5 golos","IsDisabled":true}]},
          "FullContract.AgreedPlayingTime":{"DisplayValue":"Jogador Importante","SortValue":23},
          "FullContract.FutureAgreedPlayingTime":{"DisplayValue":"-","SortValue":0},
          "FullContract.ActualPlayingTime":{"DisplayValue":"Indesejado","SortValue":3},
          "ExpectedVsPromisedPlayingTimeText":"Menos do que o tempo prometido"}}]}
        """;

    private const string LoanedRow = """
        {"count":1,"items":[{"values":{"UniqueId":9,"Name":"Gui","LoanClub.Name":"Eibar","LoanContract.EndDate":"2031-06-30",
          "LoanContract.StartDate":"2030-07-13","LoanContract.Wage":{"DisplayValue":"3,2K EUR p/m","SortValue":740},
          "LoanContract.LoanClubWageContribution":"37,5K EUR p/m durante o emprestimo",
          "LoanContract.LoanPlayingMonthlyFee":{"DisplayValue":"24K EUR","SortValue":20702},
          "LoanContract.LoanUnusedMonthlyFee":{"DisplayValue":"-","SortValue":0},
          "LoanContract.LoanClauses.List":[{"AddOnNameString":"O emprestimo nao pode ser rescindido","AddOnValueString":"","IsDisabled":false}],
          "LoanContract.LoanOptions.List":[{"AddOnNameString":"Opcao de compra","AddOnValueString":"825K EUR","IsDisabled":false}]}}]}
        """;

    private static (SquadBridgeClient Client, RouteHandler Game) Build(string squad = SquadRow, string loaned = LoanedRow)
    {
        var game = new RouteHandler(path =>
        {
            var url = Uri.UnescapeDataString(path);
            return url.Contains("PlayersOutOnLoan", StringComparison.Ordinal) ? loaned
                : url.StartsWith("/squad", StringComparison.Ordinal) ? squad
                : url.StartsWith("/enums", StringComparison.Ordinal) ? "{}"
                : """{"values":{"TeamName":"Real Vilanova"}}""";
        });
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return (new SquadBridgeClient(bridge, new GameVocabulary(bridge)), game);
    }

    [Fact]
    public async Task The_contract_comes_with_start_bonuses_clauses_and_the_squad_status()
    {
        var (client, game) = Build();

        var player = Assert.Single((await client.GetSquadAsync([], false, false, [], true, CancellationToken.None)).Players);

        var contract = player.Contract!;
        Assert.Equal("2029-12-30", contract.StartDate);
        Assert.Equal("2031-06-30", contract.EndDate);
        Assert.Equal("160 EUR", Assert.Single(contract.Bonuses!).Value);
        Assert.Equal(["Clausula de rescisao", "Bonus de golos (epoca)"], contract.Clauses!.Select(c => c.Name));
        Assert.Equal("2 500 EUR apos 5 golos", contract.Clauses![1].Info);
        Assert.True(contract.Clauses[1].Disabled);
        Assert.Null(contract.Clauses[0].Info);
        Assert.Equal("Jogador Importante", player.SquadStatus!.Agreed);
        Assert.Null(player.SquadStatus.Future);
        Assert.Equal("Indesejado", player.SquadStatus.Actual);
        Assert.Equal("Menos do que o tempo prometido", player.SquadStatus.ComparedWithAgreed);
        Assert.Null(player.Loan);
        var squadRead = Uri.UnescapeDataString(game.Paths.Single(p => p.StartsWith("/squad")));
        Assert.Contains(ContractConstants.StartDate, squadRead);
        Assert.DoesNotContain(ContractConstants.LoanWage, squadRead);
    }

    [Fact]
    public async Task Without_includeContracts_none_of_it_is_read()
    {
        var (client, game) = Build();

        var player = Assert.Single((await client.GetSquadAsync([], false, false, [], cancellationToken: CancellationToken.None)).Players);

        Assert.Null(player.Contract);
        Assert.Null(player.SquadStatus);
        Assert.DoesNotContain(ContractConstants.StartDate, Uri.UnescapeDataString(game.Paths.Single(p => p.StartsWith("/squad"))));
    }

    [Fact]
    public async Task A_later_seasons_playing_time_that_is_pending_does_not_make_the_contract_incomplete_but_a_pending_clause_list_does()
    {
        var pendingFuture = SquadRow.Replace("""{"count":1,"items":[{""", """{"count":1,"items":[{"pending":["FullContract.FutureAgreedPlayingTime"],""");
        var pendingClauses = SquadRow.Replace("""{"count":1,"items":[{""", """{"count":1,"items":[{"pending":["FullContract.ContractClauses"],""");

        var optional = Assert.Single((await Build(pendingFuture).Client.GetSquadAsync([], false, false, [], true, CancellationToken.None)).Players);
        var required = Assert.Single((await Build(pendingClauses).Client.GetSquadAsync([], false, false, [], true, CancellationToken.None)).Players);

        Assert.False(optional.ContractIncomplete);
        Assert.True(required.ContractIncomplete);
    }

    [Fact]
    public async Task A_loaned_out_player_gets_the_loan_terms_read_only_with_includeContracts()
    {
        var (client, game) = Build();

        var player = Assert.Single((await client.GetLoanedOutAsync([], false, false, [], includeContracts: true, CancellationToken.None)).Players);

        var loan = player.Loan!;
        Assert.Equal("2030-07-13", loan.StartDate);
        Assert.Equal("3,2K EUR p/m", loan.Wage!.Display);
        Assert.Equal(740m, loan.Wage.Amount);
        Assert.Equal("37,5K EUR p/m durante o emprestimo", loan.WageContribution);
        Assert.Equal("24K EUR", loan.MonthlyFee!.Display);
        Assert.Null(loan.MonthlyFee.Amount);
        Assert.Null(loan.UnusedMonthlyFee);
        Assert.Null(Assert.Single(loan.Terms!).Value);
        Assert.Equal("825K EUR", Assert.Single(loan.Options!).Value);
        Assert.Contains(ContractConstants.LoanWage, Uri.UnescapeDataString(game.Paths.Single(p => p.Contains("PlayersOutOnLoan"))));

        var (plain, plainGame) = Build();
        var without = Assert.Single((await plain.GetLoanedOutAsync([], false, false, [], cancellationToken: CancellationToken.None)).Players);
        Assert.Null(without.Loan);
        Assert.DoesNotContain(ContractConstants.LoanWage, Uri.UnescapeDataString(plainGame.Paths.Single(p => p.Contains("PlayersOutOnLoan"))));
    }

    [Fact]
    public void The_answer_leaves_out_what_is_empty_and_marks_a_greyed_out_clause()
    {
        var player = new Player
        {
            Id = 7,
            Name = "Dylan",
            Contract = new PlayerContract
            {
                Bonuses = [],
                Clauses = [new FootballManager.Domain.Transfers.ContractAddOn { Name = "Clausula", Value = "1M", Disabled = true }]
            }
        };

        var response = player.Adapt<PlayerResponse>();

        Assert.Null(response.Contract!.Bonuses);
        Assert.True(Assert.Single(response.Contract.Clauses!).Disabled);
        Assert.Null(response.Loan);
        Assert.Null(response.SquadStatus);
    }
}
