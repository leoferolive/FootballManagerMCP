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

// The contract get_squad adds with includeContract. The values are shaped like the plugin's answers for squad players
// of an FM27 27.1.1 save (wage as a number with its written form, status and type as sorted values).
public class SquadContractTests
{
    private const string FullTime = """
        {"Name":"Saulo","FullContract.EndDate":"2028-07-07","FullContract.HasEndDate":true,"FullContract.ContractType":{"SortValue":2,"DisplayValue":"Prazo fixo"},"FullContract.ContractStatusWithType":{"SortValue":1,"DisplayValue":"Contrato profissional"},"ContextContractWeeklyWage":{"PropertyValue":3500,"DisplayValue":"R$ 24.000 p/m"},"TransferValueRange":{"AskingPrice":-1,"TransferValueRangeString":"R$ 1,2M - R$ 2M"},"TransferStatusDetails":{"TransferStatusCategory":2,"TransferStatusDescription":{"Text":"Indefinido"}},"CanBeOfferedContract":true,"ActiveTransferOffersCount":1}
        """;

    private const string Amateur = """
        {"Name":"Garoto","FullContract.EndDate":"1900-01-01","FullContract.HasEndDate":false,"FullContract.ContractType":{"SortValue":0,"DisplayValue":"Mensal"},"FullContract.ContractStatusWithType":{"SortValue":0,"DisplayValue":"Contrato amador"},"ContextContractWeeklyWage":{"PropertyValue":0,"DisplayValue":"N/A"},"TransferValueRange":{"AskingPrice":7500,"TransferValueRangeString":"0 R$"},"TransferStatusDetails":{"TransferStatusDescription":{"Text":"Na lista"}},"CanBeOfferedContract":false,"ActiveTransferOffersCount":0}
        """;

    [Fact]
    public async Task The_contract_paths_are_asked_for_only_with_includeContract_and_nothing_else_changes()
    {
        var plugin = new FakeSquadGame(FullTime);

        var without = await Client(plugin).GetSquadAsync([], false, false, [], cancellationToken: CancellationToken.None);
        Assert.DoesNotContain(ContractConstants.Wage, plugin.Props!);
        Assert.DoesNotContain(ContractConstants.ActiveOffersCount, plugin.Props!);
        Assert.Null(Assert.Single(without.Players).Contract);
        Assert.Null(without.Warnings);

        await Client(plugin).GetSquadAsync([], false, false, [], includeContract: true, CancellationToken.None);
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
        Assert.Equal("R$ 24.000 p/m", contract.Wage);
        Assert.Equal(3500, contract.WageRaw);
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
        Assert.Null(contract.WageRaw);
        Assert.Equal(7500, contract.AskingPrice);
        Assert.Equal("Na lista", contract.TransferStatus);
        Assert.False(contract.CanBeOfferedContract);
        Assert.Equal(0, contract.ActiveTransferOffersCount);
    }

    [Fact]
    public async Task A_value_the_game_has_not_answered_is_null_and_the_squad_warns_who_it_happened_to()
    {
        // The game sends some values only with a screen's context: the wage is pending, the rest arrived.
        var partial = """{"Name":"Saulo","FullContract.EndDate":"2028-07-07","FullContract.HasEndDate":true,"CanBeOfferedContract":true}""";
        var plugin = new FakeSquadGame(partial, pending: [ContractConstants.Wage]);

        var squad = await Client(plugin).GetSquadAsync([], false, false, [], true, CancellationToken.None);

        var contract = squad.Players[0].Contract!;
        Assert.Null(contract.Wage);
        Assert.Null(contract.WageRaw);
        Assert.Null(contract.ActiveTransferOffersCount);
        Assert.Equal("2028-07-07", contract.EndDate);
        Assert.Contains("Saulo", Assert.Single(squad.Warnings!));
    }

    [Fact]
    public async Task The_service_passes_includeContract_on_and_keeps_the_clients_warnings_with_its_own()
    {
        var game = Substitute.For<ISquadGameClient>();
        game.GetSquadAsync(default!, default, default, default!, default, default)
            .ReturnsForAnyArgs(new Squad { TeamName = "Ituano", Players = [new Player { Id = 1, Name = "A" }], Warnings = ["from the game"] });

        var squad = (await new SquadService(game).GetSquadAsync(includeContract: true, playerIds: [1, 99])).Value;

        await game.Received(1).GetSquadAsync(
            Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), false, false, Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), true, Arg.Any<CancellationToken>());
        Assert.Equal(2, squad.Warnings!.Count);
        Assert.Equal("from the game", squad.Warnings[0]);
    }

    [Fact]
    public async Task The_MCP_tool_sends_includeContract_only_when_asked()
    {
        var handler = new RecordingHandler("{}");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("FootballManagerApi").Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5120") });

        await SquadTools.GetSquad(factory);
        await SquadTools.GetSquad(factory, includeContract: true);

        Assert.DoesNotContain("includeContract", handler.Requests[0].Uri!.Query);
        Assert.Contains("includeContract=true", handler.Requests[1].Uri!.Query);
    }

    private static SquadBridgeClient Client(FakeSquadGame plugin)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(plugin) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return new SquadBridgeClient(bridge, new GameVocabulary(bridge));
    }

    // The plugin with one player in the squad, keeping the paths the squad read asked for.
    private sealed class FakeSquadGame(string player, string[]? pending = null) : HttpMessageHandler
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
                body = $$"""{"count":1,"items":[{"source":{"$ref":"Person","index":1},"values":{{player}},"pending":{{pendingJson}}}]}""";
            }
            else
            {
                body = path.StartsWith("/enums") ? "{}" : """{"values":{"TeamName":"Ituano"}}""";
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
