using FootballManager.Api.Mappings;
using FootballManager.Domain.Players;
using FootballManager.Application.Interfaces;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Mappings;
using Mapster;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// get_squad's includeRegistration and includeDiscipline (port of upstream 1edb4eb), and the game's names for ineligibility reasons.
public class SquadRegistrationDisciplineTests
{
    static SquadRegistrationDisciplineTests()
    {
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
    }

    private const string Squad = """
        {"count":2,"items":[
          {"source":{"$ref":"Person","index":100},"values":{"UniqueId":1,"BansOverview":[
            {"Reason":"Acumulacao","BanScopeString":"Liga","Name":"Mais um amarelo e fica suspenso","BanIsActive":false,"BanCountCompleted":4,"BanCountRemaining":1,"BanCountTotal":5,"BanTotalYellowCards":4,"BanTotalRedCards":0},
            {"Reason":"Vermelho","BanScopeString":"Taca","Name":"Expulso","BanDuration":2,"BanDurationString":"2 jogos","BanIsActive":true}]}},
          {"source":{"$ref":"Person","index":101},"values":{"UniqueId":2,"BansOverview":[]}}]}
        """;

    private const string Comps = """
        {"count":2,"items":[
          {"values":{"Competition.UniqueId":10,"Competition.Name":"Liga","IsWindowOpen":true,"RegistrationDaysLeft":"3 dias","DeadlineDate":"2028-09-01","MaxSquadSize":25,"CurrentlyMeetsRule":true,"RegisteredPlayersCount":1,"UnregisteredPlayersCount":0,
            "RegisteredPlayers":[{"$ref":"Person","index":100}],"UnregisteredPlayers":[]}},
          {"values":{"Competition.UniqueId":20,"Competition.Name":"Taca","IsWindowOpen":false,"DeadlineDate":"1900-01-01","MaxSquadSize":0,"RegisteredPlayersCount":0,"UnregisteredPlayersCount":1,
            "RegisteredPlayers":[],"UnregisteredPlayers":[{"$ref":"Person","index":100}]}}]}
        """;

    private static (SquadBridgeClient Client, RouteHandler Game) Build(string nextCompetition = """{"values":{"Team.NextFixture.Competition.UniqueId":20}}""")
    {
        var game = new RouteHandler(path =>
        {
            var url = Uri.UnescapeDataString(path);
            return url.Contains("SquadRegistrationComps", StringComparison.Ordinal) ? Comps
                : url.StartsWith("/squad", StringComparison.Ordinal) ? Squad
                : url.Contains("NextFixture.Competition", StringComparison.Ordinal) ? nextCompetition
                : "{}";
        });
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return (new SquadBridgeClient(bridge, new GameVocabulary(bridge)), game);
    }

    private static (SquadBridgeClient Client, RouteHandler Game) BuildWith(string comps, string squadRows = Squad)
    {
        var game = new RouteHandler(path =>
        {
            var url = Uri.UnescapeDataString(path);
            return url.Contains("SquadRegistrationComps", StringComparison.Ordinal) ? comps
                : url.StartsWith("/squad", StringComparison.Ordinal) ? squadRows
                : url.Contains("NextFixture.Competition", StringComparison.Ordinal) ? """{"values":{"Team.NextFixture.Competition.UniqueId":20}}"""
                : "{}";
        });
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return (new SquadBridgeClient(bridge, new GameVocabulary(bridge)), game);
    }

    // The Cup's lists pending and its counts and window not sent: nobody gets a status there, and the unknowns stay null.
    private const string PendingComps = """
        {"count":2,"items":[
          {"values":{"Competition.UniqueId":10,"Competition.Name":"Liga","RegisteredPlayers":[{"$ref":"Person","index":100}],"UnregisteredPlayers":[]}},
          {"values":{"Competition.UniqueId":20,"Competition.Name":"Taca"},"pending":["RegisteredPlayers","UnregisteredPlayers","IsWindowOpen","RegisteredPlayersCount"]}]}
        """;

    [Fact]
    public async Task A_competition_whose_lists_are_pending_gives_no_status_and_a_warning_naming_it()
    {
        var (client, _) = BuildWith(PendingComps);
        var squad = TwoPlayers();

        await client.AddExtrasAsync(squad, new SquadExtras(Registration: true), CancellationToken.None);

        Assert.Equal(["Liga"], squad.Players[0].Registrations.Select(r => r.Competition));
        Assert.Equal([RegistrationStatus.Exempt], squad.Players[1].Registrations.Select(r => r.Status));
        Assert.Null(squad.Registrations![1].IsWindowOpen);
        Assert.Null(squad.Registrations[1].RegisteredCount);
        Assert.True(NextMatchAvailability.Of(squad.Players[0]).Available);
        Assert.Contains(squad.Warnings!, w => w.Contains("Taca") && w.Contains("unanswered"));
    }

    [Fact]
    public async Task A_player_without_a_source_index_gets_no_registration_and_is_named()
    {
        var (client, _) = BuildWith(Comps, """{"count":1,"items":[{"values":{"UniqueId":1,"BansOverview":[]}}]}""");
        var squad = TwoPlayers();

        await client.AddExtrasAsync(squad, new SquadExtras(Registration: true), CancellationToken.None);

        Assert.Empty(squad.Players[0].Registrations);
        Assert.Contains(squad.Warnings!, w => w.Contains("A, B") && w.Contains("couldn't be matched"));
    }

    [Fact]
    public async Task An_empty_competition_list_is_told_apart_from_a_next_match_outside_the_registered_competitions()
    {
        var (empty, _) = BuildWith("""{"count":0,"items":[]}""");
        var squadEmpty = TwoPlayers();
        await empty.AddExtrasAsync(squadEmpty, new SquadExtras(Registration: true), CancellationToken.None);
        Assert.Contains(squadEmpty.Warnings!, w => w.Contains("sent no list of registration competitions"));

        var other = Comps.Replace("\"Competition.UniqueId\":20", "\"Competition.UniqueId\":30");
        var (client, _) = BuildWith(other);
        var squad = TwoPlayers();
        await client.AddExtrasAsync(squad, new SquadExtras(Registration: true), CancellationToken.None);
        Assert.Contains(squad.Warnings!, w => w.Contains("isn't among the competitions"));
    }

    [Fact]
    public async Task A_loaned_out_player_with_a_valid_loan_contract_is_not_marked_on_loan_in()
    {
        const string row = """{"count":1,"items":[{"values":{"UniqueId":7,"Name":"Luis","LoanClub.Name":"X","LoanContract.IsValid":true}}]}""";
        var game = new RouteHandler(path => Uri.UnescapeDataString(path).Contains("PlayersOutOnLoan") ? row : path.StartsWith("/enums") ? "{}" : """{"values":{"TeamName":"RV"}}""");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());

        var loaned = await new SquadBridgeClient(bridge, new GameVocabulary(bridge)).GetLoanedOutAsync([], false, false, [], cancellationToken: CancellationToken.None);

        Assert.False(Assert.Single(loaned.Players).IsOnLoanIn);
    }

    private static Squad TwoPlayers() => new()
    {
        TeamName = "RV",
        Players = [new Player { Id = 1, Name = "A" }, new Player { Id = 2, Name = "B" }]
    };

    [Fact]
    public async Task Nothing_asked_for_reads_nothing()
    {
        var (client, game) = Build();

        await client.AddExtrasAsync(TwoPlayers(), new SquadExtras(), CancellationToken.None);

        Assert.Empty(game.Paths);
    }

    [Fact]
    public async Task Discipline_gives_suspensions_with_matches_left_and_cards_with_a_warning_one_card_from_a_ban()
    {
        var (client, game) = Build();
        var squad = TwoPlayers();

        await client.AddExtrasAsync(squad, new SquadExtras(Discipline: true), CancellationToken.None);

        var suspension = Assert.Single(squad.Players[0].Suspensions);
        Assert.Equal("Taca", suspension.Scope);
        Assert.Equal(2, suspension.BanLength);
        Assert.Null(suspension.CountRemaining);
        Assert.Equal("Vermelho", suspension.Reason);
        var cards = Assert.Single(squad.Players[0].Discipline);
        Assert.Equal(4, cards.YellowCards);
        Assert.Equal(1, cards.CardsToNextBan);
        Assert.Equal(5, cards.BanThreshold);
        Assert.Equal("Mais um amarelo e fica suspenso", cards.Warning);
        Assert.Empty(squad.Players[1].Suspensions);
        Assert.Null(squad.Registrations);
        Assert.DoesNotContain(game.Paths, p => Uri.UnescapeDataString(p).Contains("SquadRegistrationComps"));
        Assert.Contains(game.Paths, p => Uri.UnescapeDataString(p).Contains("BansOverview"));
    }

    [Fact]
    public async Task The_warning_follows_the_number_of_cards_left_not_the_text()
    {
        var (suspensions, cards) = SquadExtrasMapper.Discipline(
        [
            new BridgeBanOverviewDto { BanScopeString = "Liga", BanCountRemaining = 1, BanCountTotal = 5, BanTotalYellowCards = 4, BanCountCompleted = 4 },
            new BridgeBanOverviewDto { BanScopeString = "Taca", BanCountRemaining = 3, BanCountTotal = 5, BanTotalYellowCards = 2, Name = "Texto qualquer" }
        ]);

        Assert.Empty(suspensions);
        Assert.Equal("One card away from a suspension", cards[0].Warning);
        Assert.Null(cards[1].Warning);
    }

    [Fact]
    public async Task Registration_gives_each_competition_and_each_players_status_by_the_games_lists()
    {
        var (client, _) = Build();
        var squad = TwoPlayers();

        await client.AddExtrasAsync(squad, new SquadExtras(Registration: true), CancellationToken.None);

        Assert.Equal(["Liga", "Taca"], squad.Registrations!.Select(r => r.Competition));
        Assert.Equal(25, squad.Registrations![0].MaxSquadSize);
        Assert.Null(squad.Registrations[1].MaxSquadSize);
        Assert.Null(squad.Registrations[1].DeadlineDate);
        Assert.False(squad.Registrations[0].IsNextMatchCompetition);
        Assert.True(squad.Registrations[1].IsNextMatchCompetition);
        Assert.Equal([RegistrationStatus.Registered, RegistrationStatus.Unregistered], squad.Players[0].Registrations.Select(r => r.Status));
        Assert.Equal([RegistrationStatus.Exempt, RegistrationStatus.Exempt], squad.Players[1].Registrations.Select(r => r.Status));
    }

    [Fact]
    public async Task A_player_not_registered_for_the_next_matchs_competition_cannot_play_it()
    {
        var (client, _) = Build();
        var squad = TwoPlayers();
        await client.AddExtrasAsync(squad, new SquadExtras(Registration: true), CancellationToken.None);

        var first = NextMatchAvailability.Of(squad.Players[0]);
        var second = NextMatchAvailability.Of(squad.Players[1]);

        Assert.False(first.Available);
        var reason = Assert.Single(first.Reasons!);
        Assert.Equal("NotRegistered", reason.Key);
        Assert.Equal("Taca", reason.Detail);
        Assert.True(second.Available);
    }

    [Fact]
    public async Task Without_the_next_competition_registration_is_listed_but_does_not_block_and_a_warning_says_why()
    {
        var (client, _) = Build("""{"values":{},"pending":["Team.NextFixture.Competition.UniqueId"]}""");
        var squad = TwoPlayers();

        await client.AddExtrasAsync(squad, new SquadExtras(Registration: true), CancellationToken.None);

        Assert.All(squad.Registrations!, r => Assert.False(r.IsNextMatchCompetition));
        Assert.True(NextMatchAvailability.Of(squad.Players[0]).Available);
        Assert.Contains("competition of the next match wasn't read", Assert.Single(squad.Warnings!));
    }

    [Fact]
    public void An_ineligibility_the_game_names_as_unregistered_is_NotRegistered_without_doubling_the_registration_reason()
    {
        var player = new Player
        {
            Id = 1,
            Name = "X",
            Statuses = [new PlayerStatus { Key = "UnregisteredOutsideWindow", Label = "x", IneligibilityReason = 10 }],
            Registrations = [new PlayerRegistration { CompetitionId = 10, Competition = "Liga", Status = RegistrationStatus.Unregistered, IsNextMatchCompetition = true }]
        };

        var result = NextMatchAvailability.Of(player);

        Assert.Equal("NotRegistered", Assert.Single(result.Reasons!).Key);
    }

    private static BridgePlayerStatusDto Row(int reason) => new() { StatusFlag = -1, IneligibilityReason = reason, StatusTitleFull = "x" };

    [Fact]
    public void An_ineligibility_reason_takes_the_games_enum_name_when_it_sent_one_and_our_key_when_not()
    {
        var withEnum = Row(10).BuildAdapter()
            .AddParameters(FootballManager.Infrastructure.Mappings.MappingConfig.IneligibilityKeysParameter, new Dictionary<long, string> { [10] = "UnregisteredOutsideWindow" })
            .AdaptToType<PlayerStatus>();
        var without = Row(10).Adapt<PlayerStatus>();
        var suspended = Row(1).Adapt<PlayerStatus>();

        Assert.Equal("UnregisteredOutsideWindow", withEnum.Key);
        Assert.Equal("Ineligible", without.Key);
        Assert.Equal("Suspended", suspended.Key);
    }

    [Fact]
    public async Task A_game_without_the_ineligibility_enum_gives_none_instead_of_failing()
    {
        var game = new RouteHandler(_ => """{"error":"No loaded assembly has an enum named FM.UI.PlayerIneligibilityReasonFlag."}""",
            _ => System.Net.HttpStatusCode.BadRequest);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        var vocabulary = new GameVocabulary(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));

        Assert.Empty(await vocabulary.IneligibilityKeysAsync(CancellationToken.None));
    }

    [Fact]
    public async Task The_ineligibility_enum_is_read_once_by_value()
    {
        var game = new RouteHandler(_ => """{"FM.UI.PlayerIneligibilityReasonFlag":{"Suspended":1,"UnregisteredOutsideWindow":10}}""");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        var vocabulary = new GameVocabulary(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));

        var keys = await vocabulary.IneligibilityKeysAsync(CancellationToken.None);
        await vocabulary.IneligibilityKeysAsync(CancellationToken.None);

        Assert.Equal("UnregisteredOutsideWindow", keys[10]);
        Assert.Single(game.Paths);
    }

    [Fact]
    public void A_valid_loan_contract_marks_a_player_on_loan_in()
    {
        var onLoan = new BridgePlayerDto { Id = 1, Name = "A", LoanIsValid = true }.Adapt<Player>();
        var own = new BridgePlayerDto { Id = 2, Name = "B", LoanIsValid = false }.Adapt<Player>();

        Assert.True(onLoan.IsOnLoanIn);
        Assert.False(own.IsOnLoanIn);
    }
}
