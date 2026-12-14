using FootballManager.Application.Interfaces;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Constants;
using McpServer.Tools;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// get_squad's includeLoanedOut: the club's players on loan elsewhere, a list the squad read leaves out (issue 153).
public class SquadLoanedOutTests
{
    static SquadLoanedOutTests()
    {
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
    }

    private const string LoanedRow = """
        {"count":1,"items":[{"values":{"UniqueId":2000100683,"Name":"Gui Miranda","Age":21,"Club.Name":"Atletico Vizinho","LoanClub.Name":"Atletico Vizinho","LoanContract.EndDate":"2028-12-31","FullContract.EndDate":"2029-06-30","FullContract.HasEndDate":true}}]}
        """;

    private static (SquadBridgeClient Client, RouteHandler Game) Build(string loanedJson = LoanedRow)
    {
        var game = new RouteHandler(path =>
            Uri.UnescapeDataString(path).Contains($"list={TeamConstants.OutOnLoan}&", StringComparison.Ordinal) ? loanedJson
            : path.StartsWith("/enums") ? "{}"
            : """{"values":{"TeamName":"Real Vilanova"}}""");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return (new SquadBridgeClient(bridge, new GameVocabulary(bridge)), game);
    }

    [Fact]
    public async Task The_loaned_out_list_is_read_with_the_club_and_the_contract_paths_when_asked()
    {
        var (client, game) = Build();

        var players = (await client.GetLoanedOutAsync([], false, false, [], includeContracts: true, CancellationToken.None)).Players;

        var player = Assert.Single(players);
        Assert.Equal(2000100683, player.Id);
        Assert.Equal("Gui Miranda", player.Name);
        Assert.Equal(21, player.Age);
        Assert.Equal("Atletico Vizinho", player.LoanClub);
        Assert.Equal("2028-12-31", player.LoanEndDate);
        Assert.Equal("2029-06-30", player.Contract!.EndDate);
        var request = Uri.UnescapeDataString(game.Paths.Single(p => p.Contains("PlayersOutOnLoan")));
        Assert.Contains(ContractConstants.Wage, request);
        Assert.Contains("contexts=true", request);
        Assert.Contains(TeamConstants.LoanClubName, request);
        Assert.Contains(TeamConstants.LoanEndDate, request);
    }

    // Read live on 27.2.0 (issue 211): a suspension or an ineligibility comes as a team status row with no flag (-1) and an
    // IneligibilityReason; it was dropped with the other flagless rows before.
    [Fact]
    public async Task A_flagless_status_row_with_an_ineligibility_reason_is_kept_as_suspended_or_ineligible()
    {
        const string row = """
            {"count":1,"items":[{"values":{"UniqueId":7,"Name":"Luis","LoanClub.Name":"X","PlayerStatus":[{"StatusFlag":-1,"IneligibilityReason":0,"StatusTitleFull":"Nada"}],"PlayerStatusFlagsForTeam":[{"StatusFlag":-1,"IneligibilityReason":1,"StatusTitleShort":"Sus","StatusTitleFull":"Suspenso","StatusReason":"Suspenso para o próximo jogo","StatusType":0},{"StatusFlag":-1,"IneligibilityReason":24,"StatusTitleFull":"Inelegível","StatusReason":"Jogadores à experiência não são elegíveis","StatusType":2}]}}]}
            """;
        var (client, _) = Build(row);

        var player = Assert.Single((await client.GetLoanedOutAsync([], false, false, [], cancellationToken: CancellationToken.None)).Players);

        Assert.Equal(["Suspended", "Ineligible"], player.Statuses.Select(s => s.Key));
        Assert.Equal("Suspenso para o próximo jogo", player.Statuses[0].Detail);
        Assert.Equal([1, 24], player.Statuses.Select(s => s.IneligibilityReason ?? 0));
    }

    [Fact]
    public async Task Without_the_flags_the_contract_and_attributes_are_not_read()
    {
        var (client, game) = Build();

        var player = Assert.Single((await client.GetLoanedOutAsync([], false, false, [], cancellationToken: CancellationToken.None)).Players);

        Assert.Null(player.Contract);
        Assert.Empty(player.Attributes);
        Assert.DoesNotContain(ContractConstants.Wage, Uri.UnescapeDataString(game.Paths.Single(p => p.Contains("PlayersOutOnLoan"))));
    }

    [Fact]
    public async Task The_service_reads_the_loaned_out_only_when_asked_and_playerIds_find_them()
    {
        var game = Substitute.For<ISquadGameClient>();
        game.GetSquadAsync(default!, default, default, default!, default).ReturnsForAnyArgs(new Squad { TeamName = "RV", Players = [new Player { Id = 1, Name = "A" }] });
        game.GetLoanedOutAsync(default!, default, default, default!, default).ReturnsForAnyArgs(new LoanedOut([new Player { Id = 2, Name = "Gui", LoanClub = "X" }, new Player { Id = 3, Name = "Other" }], []));
        var service = new SquadService(game);

        var without = (await service.GetSquadAsync()).Value;
        await game.DidNotReceiveWithAnyArgs().GetLoanedOutAsync(default!, default, default, default!, default);
        Assert.Null(without.LoanedOut);

        var with = (await service.GetSquadAsync(playerIds: [2, 99], includeLoanedOut: true)).Value;
        Assert.Equal(2, Assert.Single(with.LoanedOut!).Id);
        Assert.Empty(with.Players);
        var warning = Assert.Single(with.Warnings!);
        Assert.Contains("99", warning);
        Assert.Contains("or on loan out", warning);
        Assert.DoesNotContain("2,", warning);
    }

    [Fact]
    public async Task A_loaned_out_player_with_an_incomplete_contract_is_named_in_the_warning()
    {
        var game = Substitute.For<ISquadGameClient>();
        game.GetSquadAsync(default!, default, default, default!, default).ReturnsForAnyArgs(new Squad { TeamName = "RV" });
        game.GetLoanedOutAsync(default!, default, default, default!, default).ReturnsForAnyArgs(new LoanedOut([new Player { Id = 2, Name = "Gui", ContractIncomplete = true }], []));

        var squad = (await new SquadService(game).GetSquadAsync(includeContracts: true, includeLoanedOut: true)).Value;

        Assert.Contains("Gui", Assert.Single(squad.Warnings!));
    }

    [Fact]
    public async Task Rows_with_a_missing_or_repeated_id_keep_their_own_club()
    {
        var rows = """
            {"count":3,"items":[
            {"values":{"UniqueId":5,"Name":"Um","LoanClub.Name":"Clube A","LoanContract.EndDate":"2028-12-31"}},
            {"values":{"UniqueId":5,"Name":"Dois","LoanClub.Name":"Clube B"}},
            {"values":{"Name":"Tres","LoanClub.Name":"Clube C"}}]}
            """;
        var (client, _) = Build(rows);

        var players = (await client.GetLoanedOutAsync([], false, false, [], cancellationToken: CancellationToken.None)).Players;

        Assert.Equal(["Clube A", "Clube B", "Clube C"], players.Select(p => p.LoanClub));
        Assert.Equal(["2028-12-31", null, null], players.Select(p => p.LoanEndDate));
    }

    [Fact]
    public async Task A_loaned_out_row_without_a_name_is_warned_about_as_a_loaned_out_player()
    {
        var rows = """{"count":3,"items":[{"values":{"UniqueId":7,"LoanClub.Name":"Clube A"}},{"values":{"UniqueId":8,"Name":"Oito"}},{"values":{"UniqueId":9,"Name":"Nove"}}]}""";
        var (client, _) = Build(rows);

        var loaned = await client.GetLoanedOutAsync([], false, false, [], cancellationToken: CancellationToken.None);

        Assert.Equal("player 7", loaned.Players[0].Name);
        Assert.Contains("loaned-out player 7", Assert.Single(loaned.Warnings));
    }

    [Fact]
    public async Task A_dropped_row_before_a_kept_one_does_not_shift_the_clubs()
    {
        // The first row has neither a name nor an id: it is left out, and the second row keeps its own club.
        var rows = """
            {"count":2,"items":[
            {"values":{"LoanClub.Name":"Clube X","LoanContract.EndDate":"2029-01-01"}},
            {"values":{"UniqueId":4,"Name":"Quatro","LoanClub.Name":"Clube A","LoanContract.EndDate":"2028-12-31"}},
            {"values":{"UniqueId":6,"Name":"Seis","LoanClub.Name":"Clube B"}}]}
            """;
        var (client, _) = Build(rows);

        var loaned = await client.GetLoanedOutAsync([], false, false, [], cancellationToken: CancellationToken.None);

        Assert.Equal(["Quatro", "Seis"], loaned.Players.Select(p => p.Name));
        Assert.Equal(["Clube A", "Clube B"], loaned.Players.Select(p => p.LoanClub));
        Assert.Equal(["2028-12-31", null], loaned.Players.Select(p => p.LoanEndDate));
        Assert.Contains("1 player(s)", Assert.Single(loaned.Warnings).Replace("loaned-out ", ""));
    }

    [Fact]
    public async Task The_services_warnings_include_the_loaned_out_reads()
    {
        var game = Substitute.For<ISquadGameClient>();
        game.GetSquadAsync(default!, default, default, default!, default).ReturnsForAnyArgs(new Squad { TeamName = "RV", Warnings = ["squad one"] });
        game.GetLoanedOutAsync(default!, default, default, default!, default).ReturnsForAnyArgs(new LoanedOut([], ["loaned one"]));

        var squad = (await new SquadService(game).GetSquadAsync(includeLoanedOut: true)).Value;

        Assert.Equal(["squad one", "loaned one"], squad.Warnings);
    }

    [Fact]
    public async Task Positions_narrow_the_loaned_out_too()
    {
        var game = Substitute.For<ISquadGameClient>();
        game.GetSquadAsync(default!, default, default, default!, default).ReturnsForAnyArgs(new Squad { TeamName = "RV" });
        game.GetLoanedOutAsync(default!, default, default, default!, default).ReturnsForAnyArgs(new LoanedOut(
        [
            new Player { Id = 1, Name = "Zagueiro", PositionCodes = [FootballManager.Domain.Tactics.PitchPosition.DC] },
            new Player { Id = 2, Name = "Atacante", PositionCodes = [FootballManager.Domain.Tactics.PitchPosition.ST] }
        ], []));

        var squad = (await new SquadService(game).GetSquadAsync(positions: ["ST"], includeLoanedOut: true)).Value;

        Assert.Equal(2, Assert.Single(squad.LoanedOut!).Id);
    }

    [Fact]
    public async Task The_MCP_tool_sends_includeLoanedOut_only_when_asked()
    {
        var handler = new RecordingHandler("{}");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("FootballManagerApi").Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5120") });

        await SquadTools.GetSquad(factory);
        await SquadTools.GetSquad(factory, includeLoanedOut: true);

        Assert.DoesNotContain("includeLoanedOut", handler.Requests[0].Uri!.Query);
        Assert.Contains("includeLoanedOut=true", handler.Requests[1].Uri!.Query);
    }
}
