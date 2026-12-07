using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Common;
using FootballManager.Domain.Transfers;
using FootballManager.Infrastructure.Clients;
using Mapster;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

// get_transfer_status: the plugin's answers (Fixtures/Transfers, captured live in issue #114: FM27 27.1.1, Ituano, 2028-07-17)
// through the client, the service and the response.
public class TransferStatusTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    static TransferStatusTests()
    {
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
    }

    private static string Fixture(string name, [CallerFilePath] string path = "")
    {
        return File.ReadAllText(Path.Combine(Path.GetDirectoryName(path)!, "Fixtures", "Transfers", name + ".json"), Encoding.UTF8);
    }

    // The game, answering from the captured files: /squad, the date, and each base read by its base path.
    private sealed class FakeGame
    {
        public JsonObject Reads { get; } = JsonNode.Parse(Fixture("reads"))!.AsObject();
        public HashSet<string> FailingBases { get; } = [];
        public bool Busy { get; set; }
        public Action<JsonObject>? EditSquad { get; set; }
        public RouteHandler Handler { get; }

        public FakeGame()
        {
            Handler = new RouteHandler(Answer, path => IsFailing(path) ? HttpStatusCode.InternalServerError : HttpStatusCode.OK);
        }

        private bool IsFailing(string path) => Base(path) is { } b && FailingBases.Any(f => b.StartsWith(f, StringComparison.Ordinal));

        private static string? Base(string path) => HttpUtility.ParseQueryString(path[(path.IndexOf('?') + 1)..])["base"];

        private string Answer(string path)
        {
            if (path.StartsWith("/squad", StringComparison.Ordinal))
            {
                if (EditSquad is null)
                {
                    return Fixture("squad");
                }

                var squad = JsonNode.Parse(Fixture("squad"))!.AsObject();
                EditSquad(squad);
                return squad.ToJsonString();
            }

            if (path.Contains("root=game", StringComparison.OrdinalIgnoreCase) && path.Contains("CurrentGameDate", StringComparison.Ordinal))
            {
                return Fixture("date");
            }

            var query = HttpUtility.ParseQueryString(path[(path.IndexOf('?') + 1)..]);
            var key = query["base"];

            if (key is not null && Reads.TryGetPropertyValue(key, out var read))
            {
                return read!.ToJsonString();
            }

            // The Continue button (asked only after a failed read): idle.
            return key is null ? "{\"values\":{\"State\":\"" + (Busy ? "Processing" : "CanContinue") + "\"}}" : $"no such base {key}";
        }
    }

    private static TransfersBridgeClient Client(FakeGame game)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game.Handler) { BaseAddress = new Uri("http://localhost:5121") });
        return new TransfersBridgeClient(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));
    }

    [Fact]
    public async Task A_contract_end_approach_is_an_offer_with_its_club_date_type_and_the_games_text_for_the_fee()
    {
        var situation = await Client(new FakeGame()).GetSituationAsync();

        var offer = Assert.Single(situation.IncomingOffers);
        Assert.Equal("Saulo", offer.PlayerName);
        Assert.Equal("Cartaginés", offer.Club!.Name);
        Assert.Equal(102366, offer.Club.Id);
        Assert.Equal("2029-01-01", offer.Date);
        Assert.Equal("Fim De Contrato", offer.Type);
        Assert.Null(offer.TypeId);
        Assert.Equal("0 R$", offer.Fee!.Display);
        Assert.Null(offer.Fee.Amount);
        Assert.Equal(TransferOffer.SquadListSource, offer.Source);
    }

    [Fact]
    public async Task Interest_without_an_offer_is_told_apart_and_the_offers_club_is_not_repeated_as_interest()
    {
        var situation = await Client(new FakeGame()).GetSituationAsync();

        Assert.Equal(6, situation.Interests.Count);
        Assert.DoesNotContain(situation.Interests, i => i.PlayerName == "Saulo");
        Assert.Equal(["Falada", "Falada", "Interesse activo", "Interesse activo", "Falada", "Interesse activo"], situation.Interests.Select(i => i.Kind));
        Assert.Contains(situation.Interests, i => i.Club!.Name == "Tocantinópolis" && i.Club.Id == 301331);
        Assert.All(situation.Interests, i => Assert.NotNull(i.PlayerId));
    }

    [Fact]
    public async Task When_the_offers_list_is_unanswered_the_combined_list_is_not_read_as_interest()
    {
        var game = new FakeGame
        {
            EditSquad = squad =>
            {
                var saulo = squad["items"]!.AsArray().Select(i => i!.AsObject()).Single(i => i["values"]!["Name"]!.GetValue<string>() == "Saulo");
                saulo["values"]!.AsObject().Remove("ActiveTransferOffersList");
                saulo["pending"] = new JsonArray("ActiveTransferOffersList");
            }
        };

        var situation = await Client(game).GetSituationAsync();

        Assert.DoesNotContain(situation.Interests, i => i.PlayerName == "Saulo");
        Assert.DoesNotContain(situation.IncomingOffers, o => o.PlayerName == "Saulo");
        Assert.Contains(situation.Warnings, w => w.Contains("didn't answer the offers of Saulo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unanswered_contract_end_or_status_fields_warn_that_the_expiring_and_listed_sections_may_be_incomplete()
    {
        var game = new FakeGame
        {
            EditSquad = squad =>
            {
                var saulo = squad["items"]!.AsArray().Select(i => i!.AsObject()).Single(i => i["values"]!["Name"]!.GetValue<string>() == "Saulo");
                saulo["pending"] = new JsonArray("FullContract.EndDate", "TransferStatusDetails");
            }
        };

        var situation = await Client(game).GetSituationAsync();

        Assert.Contains(situation.Warnings, w => w.Contains("contract end of Saulo", StringComparison.Ordinal) && w.Contains("expiringContracts", StringComparison.Ordinal));
        Assert.Contains(situation.Warnings, w => w.Contains("status of Saulo", StringComparison.Ordinal) && w.Contains("listed may be incomplete", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_users_own_offer_comes_from_the_transfer_activity_screen_with_the_games_numbers()
    {
        var situation = await Client(new FakeGame()).GetSituationAsync();

        var offer = Assert.Single(situation.OutgoingOffers!);
        Assert.Equal("Marcelo", offer.PlayerName);
        Assert.Equal(2002148429, offer.PlayerId);
        Assert.Equal("ABC FC", offer.Club!.Name);
        Assert.Equal(107205, offer.Club.Id);
        Assert.Equal("Transferência", offer.Type);
        Assert.Equal(1, offer.TypeId);
        Assert.Equal("Contrato", offer.Status);
        Assert.Equal(8, offer.StatusId);
        Assert.Equal(0, offer.Fee!.Amount);
        Assert.Equal("0 R$", offer.Fee.Display);
        Assert.Equal("2,7m R$ p/m", offer.Wage!.Display);
        Assert.Null(offer.Wage.Amount);
        Assert.False(offer.RequiresResponse);
        Assert.True(offer.CanRejectCancelWithdraw);
        Assert.Equal(TransferOffer.TransferActivitySource, offer.Source);
    }

    [Fact]
    public async Task The_squad_is_read_with_the_contract_end_the_loan_listing_and_the_date()
    {
        var situation = await Client(new FakeGame()).GetSituationAsync();

        Assert.Equal(new DateOnly(2028, 7, 17), situation.GameDate);
        Assert.Equal(39, situation.Players.Count);
        var saulo = situation.Players.Single(p => p.Name == "Saulo");
        Assert.Equal("2028-12-31", saulo.ContractEndDate);
        Assert.Equal(1, saulo.ActiveTransferOffersCount);
        Assert.Equal(2, saulo.TransferStatus!.Category);
        Assert.Contains(situation.Players, p => p.LoanStatus is { Category: 0, Text: "Listado" });
        Assert.Empty(situation.Warnings);
    }

    [Fact]
    public async Task The_game_is_only_read_and_each_distinct_club_is_asked_once()
    {
        var game = new FakeGame();

        await Client(game).GetSituationAsync();

        Assert.All(game.Handler.Requests, request => Assert.Equal(HttpMethod.Get, request.Method));
        Assert.All(game.Handler.Paths, path => Assert.DoesNotContain("/set", path, StringComparison.Ordinal));
        var clubReads = game.Handler.Paths.Where(p => HttpUtility.UrlDecode(p).Contains("].Club&", StringComparison.Ordinal)).ToList();
        Assert.Equal(7, clubReads.Count);
        Assert.Equal(7, clubReads.Distinct().Count());
        Assert.Contains(game.Handler.Paths, p => HttpUtility.UrlDecode(p).Contains("base=Team.Players[23].ActiveTransferOffersList[0].Club", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_club_whose_read_answers_another_club_stays_without_a_name_and_is_warned()
    {
        var game = new FakeGame();
        game.Reads["Team.Players[23].ActiveTransferOffersList[0].Club"]!["source"]!["index"] = 1;

        var situation = await Client(game).GetSituationAsync();

        var offer = Assert.Single(situation.IncomingOffers);
        Assert.Null(offer.Club!.Name);
        Assert.Contains(situation.Warnings, w => w.Contains("name of 1 club", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_offer_to_the_users_club_on_the_activity_screen_is_an_incoming_offer_and_not_a_duplicate_of_the_squads_list()
    {
        var game = new FakeGame();
        var offer = game.Reads["Team.Club.TransferActivity.TransferActivityPlayerListAll[0].TransferOffers[0]"]!["values"]!;
        offer["BuyingClub.UniqueId"] = 555;
        offer["BuyingClub.Name"] = "Buyer FC";
        offer["SellingClub.UniqueId"] = 107216;

        var situation = await Client(game).GetSituationAsync();

        Assert.Empty(situation.OutgoingOffers!);
        var received = situation.IncomingOffers.Single(o => o.Source == TransferOffer.TransferActivitySource);
        Assert.Equal("Buyer FC", received.Club!.Name);
        Assert.Equal(2, situation.IncomingOffers.Count);

        // The same offer already in the player's own list isn't added twice.
        game.Reads["Team.Club.TransferActivity.TransferActivityPlayerListAll[0].TransferOffers[0]"]!["values"]!["Person.UniqueId"] =
            situation.Players.Single(p => p.Name == "Saulo").Id;
        game.Reads["Team.Club.TransferActivity.TransferActivityPlayerListAll[0].TransferOffers[0]"]!["values"]!["BuyingClub.UniqueId"] = 102366;

        var again = await Client(game).GetSituationAsync();

        Assert.Single(again.IncomingOffers);
    }

    [Fact]
    public async Task An_unanswered_club_id_makes_the_proposal_unreadable_not_unrelated()
    {
        var game = new FakeGame();
        var record = game.Reads["Team.Club.TransferActivity.TransferActivityPlayerListAll[0].TransferOffers[0]"]!.AsObject();
        record["values"]!.AsObject().Remove("BuyingClub.UniqueId");
        record["pending"] = new JsonArray("BuyingClub.UniqueId");

        var situation = await Client(game).GetSituationAsync();

        Assert.Empty(situation.OutgoingOffers!);
        Assert.Contains(situation.Warnings, w => w.Contains("1 proposal(s)", StringComparison.Ordinal) && w.Contains("couldn't be read", StringComparison.Ordinal));
        Assert.DoesNotContain(situation.Warnings, w => w.Contains("neither the user's club", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_activity_screen_the_game_cant_read_leaves_the_users_offers_unknown_with_a_warning()
    {
        var game = new FakeGame();
        game.FailingBases.Add("Team.Club.TransferActivity");

        var situation = await Client(game).GetSituationAsync();

        Assert.Null(situation.OutgoingOffers);
        Assert.Contains(situation.Warnings, w => w.Contains("offers the user made are unknown", StringComparison.Ordinal));
        Assert.Single(situation.IncomingOffers);
    }

    private const string OfferBase = "Team.Club.TransferActivity.TransferActivityPlayerListAll[0].TransferOffers[0]";

    [Fact]
    public async Task An_activity_record_without_its_person_or_clubs_is_left_out_and_counted_when_the_game_is_idle()
    {
        var game = new FakeGame();
        var values = game.Reads[OfferBase]!["values"]!.AsObject();
        values.Remove("Person.UniqueId");
        values.Remove("BuyingClub.UniqueId");
        values.Remove("SellingClub.UniqueId");

        var situation = await Client(game).GetSituationAsync();

        Assert.Empty(situation.OutgoingOffers!);
        Assert.Contains(situation.Warnings, w => w.Contains("1 proposal(s)", StringComparison.Ordinal) && w.Contains("couldn't be read", StringComparison.Ordinal));
        Assert.DoesNotContain(situation.Warnings, w => w.Contains("neither", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_activity_record_without_its_person_while_the_game_is_busy_leaves_the_section_unknown()
    {
        var game = new FakeGame { Busy = true };
        game.Reads[OfferBase]!["values"]!.AsObject().Remove("Person.UniqueId");

        var situation = await Client(game).GetSituationAsync();

        Assert.Null(situation.OutgoingOffers);
        Assert.Contains(situation.Warnings, w => w.Contains("offers the user made are unknown", StringComparison.Ordinal) && w.Contains("busy", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_person_whose_offers_the_game_didnt_send_is_a_warning_not_zero_offers()
    {
        var game = new FakeGame();
        game.Reads["Team.Club.TransferActivity.TransferActivityPlayerListAll[0]"]!["values"]!.AsObject().Remove("TransferOffers");

        var situation = await Client(game).GetSituationAsync();

        Assert.Empty(situation.OutgoingOffers!);
        Assert.Contains(situation.Warnings, w => w.Contains("1 proposal(s)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_failure_midway_warns_that_received_offers_may_be_incomplete()
    {
        var game = new FakeGame();
        game.FailingBases.Add("Team.Club.TransferActivity.TransferActivityPlayerListAll[0].TransferOffers");

        var situation = await Client(game).GetSituationAsync();

        Assert.Null(situation.OutgoingOffers);
        Assert.Contains(situation.Warnings, w => w.Contains("may be incomplete", StringComparison.Ordinal));
    }

    [Fact]
    public void A_free_money_text_with_no_break_spaces_and_bold_tags_is_cleaned_and_a_dash_is_nothing()
    {
        var dto = new FootballManager.Infrastructure.Dtos.Transfers.BridgeActivityOfferDto
        {
            Cost = 1500000,
            FeeText = "<b>1,5m R$</b>",
            Wage = "-",
            TypeText = "-",
            StatusText = " "
        };

        var offer = dto.Adapt<TransferOffer>();

        Assert.Equal(1500000, offer.Fee!.Amount);
        Assert.Equal("1,5m R$", offer.Fee.Display);
        Assert.Null(offer.Wage);
        Assert.Null(offer.Type);
        Assert.Null(offer.Status);
    }

    private static TransferSquadPlayer Player(string name, string? end, TransferStatusInfo? status = null, TransferStatusInfo? loan = null) =>
        new() { Id = name.Length, Name = name, ContractEndDate = end, CanBeOfferedContract = true, TransferStatus = status, LoanStatus = loan };

    private static TransferStatusService Service(TransferSituation situation)
    {
        var game = Substitute.For<ITransfersGameClient>();
        game.GetSituationAsync(default).ReturnsForAnyArgs(situation);
        return new TransferStatusService(game);
    }

    [Fact]
    public async Task Contracts_ending_within_the_window_are_listed_soonest_first_with_whole_months()
    {
        var situation = new TransferSituation
        {
            GameDate = new DateOnly(2028, 7, 17),
            Players =
            [
                Player("Late", "2030-12-31"),
                Player("Soon", "2028-12-31"),
                Player("Sooner", "2028-08-16"),
                Player("Gone", "2028-07-01"),
                Player("Amateur", null),
                Player("Edge", "2029-01-17")
            ]
        };

        var report = (await Service(situation).GetTransferStatusAsync(6)).Value;

        Assert.Equal(["Gone", "Sooner", "Soon", "Edge"], report.ExpiringContracts.Select(c => c.Name));
        Assert.Equal([0, 0, 5, 6], report.ExpiringContracts.Select(c => c.MonthsLeft));
        Assert.All(report.ExpiringContracts, c => Assert.True(c.CanBeOfferedContract));
        Assert.Equal("2028-07-17", report.GameDate);
        Assert.Equal(6, report.ExpiringWithinMonths);

        var wider = (await Service(situation).GetTransferStatusAsync(0)).Value;
        Assert.Equal(["Gone", "Sooner"], wider.ExpiringContracts.Select(c => c.Name));
    }

    [Fact]
    public async Task Without_the_date_no_contract_is_listed_and_the_report_says_so()
    {
        var situation = new TransferSituation { Players = [Player("Soon", "2028-12-31")] };

        var report = (await Service(situation).GetTransferStatusAsync()).Value;

        Assert.Empty(report.ExpiringContracts);
        Assert.Null(report.GameDate);
        Assert.Contains(report.Warnings, w => w.Contains("date wasn't read", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Listed_players_are_those_with_the_listed_category_in_either_status_and_an_unknown_category_is_warned()
    {
        var listed = new TransferStatusInfo { Category = 0, Text = "Listado" };
        var undefined = new TransferStatusInfo { Category = 2, Text = "Indefinido", Hint = "o clube quer listá-lo" };
        var situation = new TransferSituation
        {
            GameDate = new DateOnly(2028, 7, 17),
            Players =
            [
                Player("Both", null, listed, listed),
                Player("Loan", null, undefined, listed),
                Player("Hint", null, undefined, undefined),
                Player("Odd", null, new TransferStatusInfo { Category = 1, Text = "Não listar" })
            ]
        };

        var report = (await Service(situation).GetTransferStatusAsync()).Value;

        Assert.Equal(["Both", "Loan"], report.Listed.Select(l => l.Name));
        Assert.True(report.Listed[0].ListedForTransfer);
        Assert.False(report.Listed[1].ListedForTransfer);
        Assert.True(report.Listed[1].ListedForLoan);
        Assert.Equal("o clube quer listá-lo", report.Listed[1].TransferStatus!.Hint);
        Assert.Contains(report.Warnings, w => w.Contains("category 1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_months_window_is_validated_and_a_closed_game_is_unavailable()
    {
        var game = Substitute.For<ITransfersGameClient>();
        var service = new TransferStatusService(game);

        Assert.IsType<ValidationError>((await service.GetTransferStatusAsync(-1)).Errors.Single());
        Assert.IsType<ValidationError>((await service.GetTransferStatusAsync(121)).Errors.Single());
        await game.DidNotReceiveWithAnyArgs().GetSituationAsync(default);

        game.GetSituationAsync(default).ThrowsAsyncForAnyArgs(new GameUnavailableException("closed"));
        Assert.IsType<GameUnavailableError>((await service.GetTransferStatusAsync(6)).Errors.Single());
    }

    [Fact]
    public async Task The_live_answers_make_the_whole_report()
    {
        var client = Client(new FakeGame());
        var service = new TransferStatusService(client);

        var report = (await service.GetTransferStatusAsync(6)).Value;

        Assert.Single(report.IncomingOffers);
        Assert.Equal(6, report.Interests.Count);
        Assert.Single(report.OutgoingOffers!);
        Assert.Single(report.Listed, l => l.ListedForLoan && !l.ListedForTransfer);
        Assert.Contains(report.ExpiringContracts, c => c.Name == "Saulo" && c.MonthsLeft == 5);
        Assert.Empty(report.Warnings);
    }

    [Fact]
    public void The_response_carries_the_raw_unit_note_leaves_out_empty_warnings_and_keeps_the_money_untouched()
    {
        var report = new TransferStatusReport
        {
            OutgoingOffers =
            [
                new TransferOffer { Source = "transferActivity", Fee = new MoneyValue { Amount = 0, Display = "0 R$" }, TypeId = 1 }
            ]
        };

        var response = report.Adapt<FootballManager.Api.Responses.Transfers.TransferStatusResponse>();

        Assert.Contains("pounds sterling", response.RawUnit, StringComparison.Ordinal);
        Assert.Null(response.Warnings);
        Assert.Equal(0, response.OutgoingOffers![0].Fee!.Amount);
        Assert.Equal("0 R$", response.OutgoingOffers[0].Fee!.Display);
        Assert.Empty(response.IncomingOffers);
    }

    [Fact]
    public async Task The_endpoint_answers_the_report_passes_the_window_and_a_bad_window_is_a_400()
    {
        var service = Substitute.For<ITransferStatusService>();
        service.GetTransferStatusAsync(0, default).ReturnsForAnyArgs(
            Result.Ok(new TransferStatusReport
            {
                GameDate = "2028-07-17",
                IncomingOffers = [new TransferOffer { PlayerName = "Saulo", Source = "squadList", Club = new TransferClub { Id = 1, Name = "Cartaginés" } }]
            }),
            Result.Fail<TransferStatusReport>(new ValidationError("expiringWithinMonths", ["no"])));

        using var custom = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(service)));
        using var client = custom.CreateClient();

        var body = await client.GetFromJsonAsync<JsonNode>("/api/v1/transfers/status?expiringWithinMonths=9");
        Assert.Equal("Cartaginés", body!["incomingOffers"]![0]!["club"]!["name"]!.GetValue<string>());
        Assert.Null(body["outgoingOffers"]);
        Assert.Null(body["warnings"]);
        Assert.NotNull(body["rawUnit"]);
        await service.Received(1).GetTransferStatusAsync(9, Arg.Any<CancellationToken>());

        using var bad = await client.GetAsync("/api/v1/transfers/status?expiringWithinMonths=999");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }
}
