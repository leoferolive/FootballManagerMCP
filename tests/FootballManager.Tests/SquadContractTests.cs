using System.Net;
using System.Text;
using FluentResults;
using FootballManager.Application.Interfaces;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Constants;
using McpServer.Tools;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// The contract get_squad adds with includeContracts. The values are shaped like the plugin's answers for squad players
// of an FM27 27.1.1 save (wage as a number with its written form, status and type as sorted values).
public class SquadContractTests
{
    static SquadContractTests()
    {
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
    }

    private const string FullTime = """
        {"Name":"Abel","FullContract.EndDate":"2028-07-07","FullContract.HasEndDate":true,"FullContract.ContractType":{"SortValue":2,"DisplayValue":"Prazo fixo"},"FullContract.ContractStatusWithType":{"SortValue":1,"DisplayValue":"Contrato profissional"},"ContextContractWeeklyWage":{"PropertyValue":3500,"DisplayValue":"R$ 24.000 p/m"},"TransferValueRange":{"AskingPrice":-1,"TransferValueRangeString":"R$ 1,2M - R$ 2M"},"TransferStatusDetails":{"TransferStatusCategory":2,"TransferStatusDescription":{"Text":"Indefinido"}},"CanBeOfferedContract":true,"ActiveTransferOffersCount":1}
        """;

    private const string Amateur = """
        {"Name":"Garoto","FullContract.EndDate":"1900-01-01","FullContract.HasEndDate":false,"FullContract.ContractType":{"SortValue":0,"DisplayValue":"Mensal"},"FullContract.ContractStatusWithType":{"SortValue":0,"DisplayValue":"Contrato amador"},"ContextContractWeeklyWage":{"PropertyValue":0,"DisplayValue":"N/A"},"TransferValueRange":{"AskingPrice":7500,"TransferValueRangeString":"0 R$"},"TransferStatusDetails":{"TransferStatusDescription":{"Text":"Na lista"}},"CanBeOfferedContract":false,"ActiveTransferOffersCount":0}
        """;

    // Real shapes from FM27 27.1.1 (Real Vilanova): a loanee's club share differs from the whole contract's wage, and for some own
    // players the club's wage is "N/D" with 0 while the whole contract's wage has a value.
    private const string Loanee = """
        {"Name":"Everaldo","FullContract.EndDate":"2027-12-31","FullContract.HasEndDate":true,"FullContract.Wage":{"DisplayValue":"13m R$ p/m","SortValue":481},"ContextContractWeeklyWage":{"DisplayValue":"2,8m R$ p/m","PropertyValue":104}}
        """;

    private const string NoClubWage = """
        {"Name":"Hugo Brandt","FullContract.EndDate":"2027-12-31","FullContract.HasEndDate":true,"FullContract.Wage":{"DisplayValue":"15m R$ p/m","SortValue":561},"ContextContractWeeklyWage":{"DisplayValue":"N/D","PropertyValue":0}}
        """;

    // Constructed payloads (not captured live): a negative amount in the save's currency for an unknown estimate (issue 127).
    [Theory]
    [InlineData("R$-6")]
    [InlineData("-6 R$")]
    [InlineData("R$ -6")]
    [InlineData("£-6")]
    [InlineData("-6K €")]
    public async Task A_negative_value_the_game_writes_for_an_unknown_estimate_is_absent(string written)
    {
        var json = $$$"""{"Name":"Lucca","TransferValueRange":{"AskingPrice":-1,"TransferValueRangeString":"{{{written}}}"}}""";

        var squad = await Client(new FakeSquadGame(json)).GetSquadAsync([], false, false, [], true, CancellationToken.None);

        Assert.Null(Assert.Single(squad.Players).Contract!.Value);
    }

    [Theory]
    [InlineData("20m R$ - 180m R$")]
    [InlineData("0 R$")]
    [InlineData("Não está à venda")]
    public async Task The_games_own_value_text_is_kept(string written)
    {
        var json = $$$"""{"Name":"Abel","TransferValueRange":{"AskingPrice":-1,"TransferValueRangeString":"{{{written}}}"}}""";

        var squad = await Client(new FakeSquadGame(json)).GetSquadAsync([], false, false, [], true, CancellationToken.None);

        Assert.Equal(written, Assert.Single(squad.Players).Contract!.Value);
    }

    [Fact]
    public async Task The_whole_contracts_wage_is_read_beside_what_the_club_pays()
    {
        var plugin = new FakeSquadGame(Loanee);

        var squad = await Client(plugin).GetSquadAsync([], false, false, [], true, CancellationToken.None);

        Assert.Contains(ContractConstants.FullWage, plugin.Props!);
        var contract = Assert.Single(squad.Players).Contract!;
        Assert.Equal(104m, contract.Wage!.Amount);
        Assert.Equal("2,8m R$ p/m", contract.Wage.Display);
        Assert.Equal(481m, contract.FullWage!.Amount);
        Assert.Equal("13m R$ p/m", contract.FullWage.Display);
    }

    [Fact]
    public async Task A_club_wage_of_N_D_is_absent_not_zero_and_the_whole_contracts_wage_is_kept()
    {
        var squad = await Client(new FakeSquadGame(NoClubWage)).GetSquadAsync([], false, false, [], true, CancellationToken.None);

        var contract = Assert.Single(squad.Players).Contract!;
        Assert.Null(contract.Wage);
        Assert.Equal(561m, contract.FullWage!.Amount);
        Assert.Equal("15m R$ p/m", contract.FullWage.Display);
    }

    [Fact]
    public async Task The_contract_paths_are_asked_for_only_with_includeContracts_and_nothing_else_changes()
    {
        var plugin = new FakeSquadGame(FullTime);

        var without = await Client(plugin).GetSquadAsync([], false, false, [], cancellationToken: CancellationToken.None);
        Assert.DoesNotContain(ContractConstants.Wage, plugin.Props!);
        Assert.DoesNotContain(ContractConstants.ActiveOffersCount, plugin.Props!);
        Assert.Null(Assert.Single(without.Players).Contract);
        Assert.Null(without.Warnings);

        await Client(plugin).GetSquadAsync([], false, false, [], includeContracts: true, CancellationToken.None);
        Assert.All(ContractConstants.SquadProperties, path => Assert.Contains(path, plugin.Props!));
        Assert.Equal(plugin.Props!.Count, plugin.Props.Distinct().Count());
    }

    [Fact]
    public async Task A_contract_is_read_as_the_game_shows_it_with_the_raw_wage_beside_the_written_one()
    {
        var squad = await Client(new FakeSquadGame(FullTime)).GetSquadAsync([], false, false, [], true, CancellationToken.None);

        var contract = Assert.Single(squad.Players).Contract!;
        Assert.Equal("Contrato profissional", contract.Status);
        Assert.Equal("Prazo fixo", contract.Type);
        Assert.Equal("2028-07-07", contract.EndDate);
        Assert.Equal("R$ 24.000 p/m", contract.Wage!.Display);
        Assert.Equal(3500m, contract.Wage.Amount);
        Assert.Equal("R$ 1,2M - R$ 2M", contract.Value);
        Assert.Null(contract.AskingPrice);
        Assert.Equal("Indefinido", contract.TransferStatus);
        Assert.True(contract.CanBeOfferedContract);
        Assert.Equal(1, contract.ActiveTransferOffersCount);
        Assert.Null(squad.Warnings);
    }

    [Fact]
    public async Task An_amateur_has_no_end_date_or_wage_and_a_set_asking_price_is_kept()
    {
        var squad = await Client(new FakeSquadGame(Amateur)).GetSquadAsync([], false, false, [], true, CancellationToken.None);

        var contract = squad.Players[0].Contract!;
        Assert.Null(contract.EndDate);
        Assert.Null(contract.Wage);
        Assert.Equal(7500m, contract.AskingPrice!.Amount);
        Assert.Null(contract.AskingPrice.Display);
        Assert.Equal("Na lista", contract.TransferStatus);
        Assert.False(contract.CanBeOfferedContract);
        Assert.Equal(0, contract.ActiveTransferOffersCount);
    }

    [Fact]
    public async Task A_value_the_game_has_not_answered_is_null_and_the_squad_warns_who_it_happened_to()
    {
        // The game sends some values only with a screen's context: the wage is pending, the rest arrived.
        var partial = """{"Name":"Abel","FullContract.EndDate":"2028-07-07","FullContract.HasEndDate":true,"CanBeOfferedContract":true}""";
        var plugin = new FakeSquadGame(partial, pending: [ContractConstants.Wage]);

        var squad = await Client(plugin).GetSquadAsync([], false, false, [], true, CancellationToken.None);

        var contract = squad.Players[0].Contract!;
        Assert.Null(contract.Wage);
        Assert.Null(contract.ActiveTransferOffersCount);
        Assert.Equal("2028-07-07", contract.EndDate);
        Assert.True(squad.Players[0].ContractIncomplete);
        Assert.True(squad.Players[0].ClubWageUnanswered);
    }

    [Fact]
    public async Task A_path_the_game_rejected_counts_as_unanswered_too()
    {
        var plugin = new FakeSquadGame(FullTime, errors: new() { [ContractConstants.ActiveOffersCount] = "unknown property" });

        var squad = await Client(plugin).GetSquadAsync([], false, false, [], true, CancellationToken.None);

        Assert.True(squad.Players[0].ContractIncomplete);
    }

    [Fact]
    public async Task The_warning_names_only_the_players_left_in_the_answer()
    {
        var game = Substitute.For<ISquadGameClient>();
        game.GetSquadAsync(default!, default, default, default!, default, default).ReturnsForAnyArgs(_ => new Squad
        {
            TeamName = "Real Vilanova",
            Players =
            [
                new Player { Id = 1, Name = "Shown", ContractIncomplete = true },
                new Player { Id = 2, Name = "Filtered", ContractIncomplete = true },
            ]
        });

        var service = new SquadService(game);
        var squad = (await service.GetSquadAsync(includeContracts: true, playerIds: [1])).Value;
        var without = (await service.GetSquadAsync(includeContracts: false)).Value;

        var warning = Assert.Single(squad.Warnings!);
        Assert.Contains("Shown", warning);
        Assert.DoesNotContain("Filtered", warning);
        Assert.Null(without.Warnings);
    }

    [Fact]
    public async Task The_service_passes_includeContracts_on_and_keeps_the_clients_warnings_with_its_own()
    {
        var game = Substitute.For<ISquadGameClient>();
        game.GetSquadAsync(default!, default, default, default!, default, default)
            .ReturnsForAnyArgs(new Squad { TeamName = "Real Vilanova", Players = [new Player { Id = 1, Name = "A" }], Warnings = ["from the game"] });

        var squad = (await new SquadService(game).GetSquadAsync(includeContracts: true, playerIds: [1, 99])).Value;

        await game.Received(1).GetSquadAsync(
            Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), false, false, Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), true, Arg.Any<CancellationToken>());
        Assert.Equal(2, squad.Warnings!.Count);
        Assert.Equal("from the game", squad.Warnings[0]);
    }

    [Fact]
    public async Task The_MCP_tool_sends_includeContracts_only_when_asked()
    {
        var handler = new RecordingHandler("{}");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("FootballManagerApi").Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5120") });

        await SquadTools.GetSquad(factory);
        await SquadTools.GetSquad(factory, includeContracts: true);

        Assert.DoesNotContain("includeContracts", handler.Requests[0].Uri!.Query);
        Assert.Contains("includeContracts=true", handler.Requests[1].Uri!.Query);
    }

    private static SquadBridgeClient Client(FakeSquadGame plugin)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(plugin) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return new SquadBridgeClient(bridge, new GameVocabulary(bridge));
    }

    // The plugin with one player in the squad, keeping the paths the squad read asked for.
    private sealed class FakeSquadGame(string player, string[]? pending = null, Dictionary<string, string>? errors = null) : HttpMessageHandler
    {
        public List<string>? Props { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            string body;

            if (path.StartsWith("/squad"))
            {
                Props = [.. System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query)["props"]!.Split(',')];
                var pendingJson = pending is null ? "null" : "[" + string.Join(',', pending.Select(p => $"\"{p}\"")) + "]";
                var errorsJson = errors is null ? "null" : System.Text.Json.JsonSerializer.Serialize(errors);
                body = $$"""{"count":1,"items":[{"source":{"$ref":"Person","index":1},"values":{{player}},"pending":{{pendingJson}},"errors":{{errorsJson}}}]}""";
            }
            else
            {
                body = path.StartsWith("/enums") ? "{}" : """{"values":{"TeamName":"Real Vilanova"}}""";
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
