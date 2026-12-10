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

// get_transfer_status: the plugin's answers (Fixtures/Transfers, captured live in issue #114: FM27 27.1.1, Real Vilanova, 2028-07-17)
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
        Assert.Equal("Abel", offer.PlayerName);
        Assert.Equal("Cartaginés", offer.Club!.Name);
        Assert.Equal(610365, offer.Club.Id);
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
        Assert.DoesNotContain(situation.Interests, i => i.PlayerName == "Abel");
        Assert.Equal(["Falada", "Falada", "Interesse activo", "Interesse activo", "Falada", "Interesse activo"], situation.Interests.Select(i => i.Kind));
        Assert.Contains(situation.Interests, i => i.Club!.Name == "Tocantinópolis" && i.Club.Id == 610625);
        Assert.All(situation.Interests, i => Assert.NotNull(i.PlayerId));
    }

    [Fact]
    public async Task When_the_offers_list_is_unanswered_the_combined_list_is_not_read_as_interest()
    {
        var game = new FakeGame
        {
            EditSquad = squad =>
            {
                var abel = squad["items"]!.AsArray().Select(i => i!.AsObject()).Single(i => i["values"]!["Name"]!.GetValue<string>() == "Abel");
                abel["values"]!.AsObject().Remove("ActiveTransferOffersList");
                abel["pending"] = new JsonArray("ActiveTransferOffersList");
            }
        };

        var situation = await Client(game).GetSituationAsync();

        Assert.DoesNotContain(situation.Interests, i => i.PlayerName == "Abel");
        Assert.DoesNotContain(situation.IncomingOffers, o => o.PlayerName == "Abel");
        Assert.Contains(situation.Warnings, w => w.Contains("didn't answer the offers of Abel", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unanswered_contract_end_or_status_fields_warn_that_the_expiring_and_listed_sections_may_be_incomplete()
    {
        var game = new FakeGame
        {
            EditSquad = squad =>
            {
                var abel = squad["items"]!.AsArray().Select(i => i!.AsObject()).Single(i => i["values"]!["Name"]!.GetValue<string>() == "Abel");
                abel["pending"] = new JsonArray("FullContract.EndDate", "TransferStatusDetails");
            }
        };

        var situation = await Client(game).GetSituationAsync();

        Assert.Contains(situation.Warnings, w => w.Contains("contract end of Abel", StringComparison.Ordinal) && w.Contains("expiringContracts", StringComparison.Ordinal));
        Assert.Contains(situation.Warnings, w => w.Contains("status of Abel", StringComparison.Ordinal) && w.Contains("listed may be incomplete", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_users_own_offer_comes_from_the_transfer_activity_screen_with_the_games_numbers()
    {
        var situation = await Client(new FakeGame()).GetSituationAsync();

        var offer = Assert.Single(situation.OutgoingOffers!);
        Assert.Equal("Moacir", offer.PlayerName);
        Assert.Equal(2000100581, offer.PlayerId);
        Assert.Equal("ABC FC", offer.Club!.Name);
        Assert.Equal(610391, offer.Club.Id);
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
        var abel = situation.Players.Single(p => p.Name == "Abel");
        Assert.Equal("2028-12-31", abel.ContractEndDate);
        Assert.Equal(1, abel.ActiveTransferOffersCount);
        Assert.Equal(2, abel.TransferStatus!.Category);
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
        offer["SellingClub.UniqueId"] = 610404;

        var situation = await Client(game).GetSituationAsync();

        Assert.Empty(situation.OutgoingOffers!);
        var received = situation.IncomingOffers.Single(o => o.Source == TransferOffer.TransferActivitySource);
        Assert.Equal("Buyer FC", received.Club!.Name);
        Assert.Equal(2, situation.IncomingOffers.Count);

        // The same offer already in the player's own list isn't added twice.
        game.Reads["Team.Club.TransferActivity.TransferActivityPlayerListAll[0].TransferOffers[0]"]!["values"]!["Person.UniqueId"] =
            situation.Players.Single(p => p.Name == "Abel").Id;
        game.Reads["Team.Club.TransferActivity.TransferActivityPlayerListAll[0].TransferOffers[0]"]!["values"]!["BuyingClub.UniqueId"] = 610365;
        game.Reads["Team.Club.TransferActivity.TransferActivityPlayerListAll[0].TransferOffers[0]"]!["values"]!["TransferOfferTypeString"] = "Fim De Contrato";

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

    // FM27 27.2.0 records (Fixtures/Transfers/terms-27.2.json, anonymised): a loan offer with its terms, a transfer offer and a
    // contract's renewal fields.
    private static JsonObject Terms(string key) => JsonNode.Parse(Fixture("terms-27.2"))![key]!.DeepClone().AsObject();

    private static int AbelId() =>
        JsonNode.Parse(Fixture("squad"))!["items"]!.AsArray().Select(i => i!["values"]!)
            .Single(v => v["Name"]!.GetValue<string>() == "Abel")["UniqueId"]!.GetValue<int>();

    [Fact]
    public async Task A_loan_offer_on_the_activity_screen_carries_its_id_answers_and_terms_as_the_table_writes_them()
    {
        var game = new FakeGame();
        game.Reads[OfferBase] = Terms("loanOffer");

        var situation = await Client(game).GetSituationAsync();

        var offer = situation.IncomingOffers.Single(o => o.Source == TransferOffer.TransferActivitySource);
        Assert.Equal(700001, offer.OfferId);
        Assert.Equal("Club B", offer.Club!.Name);
        Assert.Equal(3, offer.TypeId);
        Assert.Equal("Empréstimo", offer.Type);
        Assert.Equal(88, offer.Fee!.Amount);
        Assert.Equal("2,4m R$ (2,7m R$) p/m", offer.Fee.Display);
        Assert.False(offer.CanAccept);
        Assert.False(offer.CanStall);
        Assert.True(offer.CanRejectCancelWithdraw);
        Assert.Equal("Ordenados: 80% (90%)", offer.Terms!.FeeNote);
        Assert.Equal(["Final de Época", "Jogador Importante"], offer.Terms.Clauses);
        Assert.Equal(["Não pode ser cancelado", "Pode disputar jogos da Taça"], offer.Terms.Options);
        Assert.Equal("Final de Época", offer.Terms.Duration);
        Assert.Equal("1 cláusula, 2 opções", offer.Terms.Summary);
        Assert.Null(offer.Terms.MoreClauses);
        Assert.Empty(situation.OutgoingOffers!);
    }

    // Abel's list entry (club 610365) turned into a live-like transfer offer: "Transferência", "95m R$", dated the day it was made.
    private static Action<JsonObject> AbelOffers(params (string Type, string Fee)[] entries) => squad =>
    {
        var abel = squad["items"]!.AsArray().Select(i => i!.AsObject()).Single(i => i["values"]!["Name"]!.GetValue<string>() == "Abel");
        var list = new JsonArray();
        foreach (var (type, fee) in entries)
        {
            list.Add(new JsonObject
            {
                ["Club"] = abel["values"]!["ActiveTransferOffersList"]![0]!["Club"]!.DeepClone(),
                ["Date"] = "2028-08-10",
                ["TotalTransferCost"] = fee,
                ["TransferInterestTypeString"] = null,
                ["TransferOfferType"] = type
            });
        }

        abel["values"]!["ActiveTransferOffersList"] = list;
        abel["values"]!["ActiveTransferOffersCount"] = entries.Length;
    };

    // The person's offers on the activity screen: the given records, for Abel, from his list's club.
    private static void ScreenOffers(FakeGame game, params JsonObject[] records)
    {
        var person = "Team.Club.TransferActivity.TransferActivityPlayerListAll[0]";
        var refs = new JsonArray();
        for (var index = 0; index < records.Length; index++)
        {
            records[index]["values"]!["Person.UniqueId"] = AbelId();
            records[index]["values"]!["BuyingClub.UniqueId"] = 610365;
            game.Reads[$"{person}.TransferOffers[{index}]"] = records[index];
            refs.Add(new JsonObject { ["$ref"] = "TransferActivityTransferOffer" });
        }

        game.Reads[person]!["values"]!["TransferOffers"] = refs;
    }

    [Fact]
    public async Task The_activity_screens_record_of_an_offer_already_in_the_players_list_fills_in_its_numbers_and_answers()
    {
        var game = new FakeGame { EditSquad = AbelOffers(("Transferência", "95m\u00A0R$")) };
        ScreenOffers(game, Terms("transferOffer"));

        var situation = await Client(game).GetSituationAsync();

        var offer = Assert.Single(situation.IncomingOffers);
        Assert.Equal(TransferOffer.SquadListSource, offer.Source);
        Assert.Equal("Cartaginés", offer.Club!.Name);
        Assert.Equal("2028-08-10", offer.Date);
        Assert.Equal("Transferência", offer.Type);
        Assert.Equal(700002, offer.OfferId);
        Assert.Equal(1, offer.TypeId);
        Assert.Equal(8, offer.StatusId);
        Assert.Equal("Contrato", offer.Status);
        Assert.Equal(15282, offer.Fee!.Amount);
        Assert.Equal("95m R$", offer.Fee.Display);
        Assert.False(offer.RequiresResponse);
        Assert.True(offer.CanRejectCancelWithdraw);
        Assert.False(offer.CanAccept);
        Assert.Null(offer.Terms);
        Assert.DoesNotContain(situation.Warnings, w => w.Contains("paired", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_loan_and_a_transfer_from_the_same_club_each_fill_in_their_own_list_entry()
    {
        var game = new FakeGame { EditSquad = AbelOffers(("Empréstimo", "2,4m\u00A0R$ p/m"), ("Transferência", "95m\u00A0R$")) };
        ScreenOffers(game, Terms("transferOffer"), Terms("loanOffer"));

        var situation = await Client(game).GetSituationAsync();

        Assert.Equal(2, situation.IncomingOffers.Count);
        Assert.All(situation.IncomingOffers, o => Assert.Equal(TransferOffer.SquadListSource, o.Source));
        var loan = situation.IncomingOffers.Single(o => o.Type == "Empréstimo");
        Assert.Equal(700001, loan.OfferId);
        Assert.Equal(3, loan.TypeId);
        Assert.Equal(88, loan.Fee!.Amount);
        Assert.Equal(["Final de Época", "Jogador Importante"], loan.Terms!.Clauses);
        var transfer = situation.IncomingOffers.Single(o => o.Type == "Transferência");
        Assert.Equal(700002, transfer.OfferId);
        Assert.Equal(15282, transfer.Fee!.Amount);
        Assert.Null(transfer.Terms);
        Assert.Empty(situation.Warnings);
    }

    [Fact]
    public async Task A_record_of_another_type_is_not_merged_into_a_contract_end_entry_and_is_warned()
    {
        var game = new FakeGame();
        ScreenOffers(game, Terms("transferOffer"));

        var situation = await Client(game).GetSituationAsync();

        Assert.Equal(2, situation.IncomingOffers.Count);
        var listed = situation.IncomingOffers.Single(o => o.Source == TransferOffer.SquadListSource);
        Assert.Equal("Fim De Contrato", listed.Type);
        Assert.Null(listed.OfferId);
        Assert.Equal("0 R$", listed.Fee!.Display);
        Assert.Null(listed.Fee.Amount);
        var screen = situation.IncomingOffers.Single(o => o.Source == TransferOffer.TransferActivitySource);
        Assert.Equal(700002, screen.OfferId);
        Assert.Equal("Transferência", screen.Type);
        Assert.Contains(situation.Warnings, w => w.Contains("1 offer(s)", StringComparison.Ordinal) && w.Contains("couldn't be paired", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Two_records_of_the_same_type_for_one_list_entry_pair_only_the_first_and_warn_about_the_second()
    {
        var game = new FakeGame { EditSquad = AbelOffers(("Transferência", "95m\u00A0R$")) };
        var second = Terms("transferOffer");
        second["values"]!["UniqueId"] = 700003;
        second["values"]!["TotalTransferCost"] = 20000;
        ScreenOffers(game, Terms("transferOffer"), second);

        var situation = await Client(game).GetSituationAsync();

        Assert.Equal(2, situation.IncomingOffers.Count);
        Assert.Equal(700002, situation.IncomingOffers.Single(o => o.Source == TransferOffer.SquadListSource).OfferId);
        var own = situation.IncomingOffers.Single(o => o.Source == TransferOffer.TransferActivitySource);
        Assert.Equal(700003, own.OfferId);
        Assert.Equal(20000, own.Fee!.Amount);
        Assert.Contains(situation.Warnings, w => w.Contains("couldn't be paired", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Records_without_their_offer_id_still_fill_in_one_list_entry_only_once()
    {
        var game = new FakeGame { EditSquad = AbelOffers(("Transferência", "95m\u00A0R$")) };
        var first = Terms("transferOffer");
        first["values"]!.AsObject().Remove("UniqueId");
        first["pending"] = new JsonArray("UniqueId");
        var second = Terms("transferOffer");
        second["values"]!.AsObject().Remove("UniqueId");
        second["values"]!["TotalTransferCost"] = 20000;
        ScreenOffers(game, first, second);

        var situation = await Client(game).GetSituationAsync();

        Assert.Equal(2, situation.IncomingOffers.Count);
        var listed = situation.IncomingOffers.Single(o => o.Source == TransferOffer.SquadListSource);
        Assert.Null(listed.OfferId);
        Assert.Equal(15282, listed.Fee!.Amount);
        var own = situation.IncomingOffers.Single(o => o.Source == TransferOffer.TransferActivitySource);
        Assert.Equal(20000, own.Fee!.Amount);
        Assert.Contains(situation.Warnings, w => w.Contains("couldn't be paired", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Two_list_entries_of_the_same_type_and_club_are_not_guessed_at()
    {
        var game = new FakeGame { EditSquad = AbelOffers(("Transferência", "95m\u00A0R$"), ("Transferência", "120m\u00A0R$")) };
        ScreenOffers(game, Terms("transferOffer"));

        var situation = await Client(game).GetSituationAsync();

        Assert.Equal(3, situation.IncomingOffers.Count);
        Assert.All(situation.IncomingOffers.Where(o => o.Source == TransferOffer.SquadListSource), o => Assert.Null(o.OfferId));
        Assert.Contains(situation.Warnings, w => w.Contains("couldn't be paired", StringComparison.Ordinal));
    }

    [Fact]
    public async Task When_the_activity_screen_fails_the_warning_says_received_offers_may_lack_the_screens_fields()
    {
        var game = new FakeGame();
        game.FailingBases.Add("Team.Club.TransferActivity");

        var situation = await Client(game).GetSituationAsync();

        Assert.Contains(situation.Warnings, w => w.Contains("offerId", StringComparison.Ordinal) && w.Contains("canAccept", StringComparison.Ordinal));
    }

    [Fact]
    public void Empty_dash_and_tagged_terms_are_cleaned_and_no_terms_at_all_is_null()
    {
        var dto = new FootballManager.Infrastructure.Dtos.Transfers.BridgeActivityOfferDto
        {
            FeeNote = "",
            Clauses1 = "-",
            Clauses2 = " ",
            Options1 = "",
            Duration = "",
            TermsSummary = "-",
            HiddenClauses = 0
        };

        Assert.Null(dto.Adapt<TransferOffer>().Terms);

        dto.Clauses2 = "<b>Opção de compra</b>";
        dto.HiddenClauses = 2;
        var terms = dto.Adapt<TransferOffer>().Terms!;

        Assert.Equal(["Opção de compra"], terms.Clauses);
        Assert.Empty(terms.Options);
        Assert.Equal(2, terms.MoreClauses);
        Assert.Null(terms.FeeNote);
    }

    [Fact]
    public async Task The_squad_read_brings_what_a_renewal_needs_and_expiring_contracts_carry_it()
    {
        var contract = Terms("contract");
        var game = new FakeGame
        {
            EditSquad = squad =>
            {
                var abel = squad["items"]!.AsArray().Select(i => i!.AsObject()).Single(i => i["values"]!["Name"]!.GetValue<string>() == "Abel");
                foreach (var (key, value) in contract)
                {
                    abel["values"]![key] = value!.DeepClone();
                }
            }
        };
        var client = Client(game);

        var situation = await client.GetSituationAsync();

        var abel = situation.Players.Single(p => p.Name == "Abel");
        Assert.Equal(1502, abel.Wage!.Amount);
        Assert.Equal("40m\u00A0R$ p/m", abel.Wage.Display);
        Assert.Equal("Jogador Excedentário", abel.SquadStatus);
        Assert.Equal("Adiar decisão", abel.RenewalAdvice);
        Assert.Equal(["Restantes Prémios de Lealdade", "Bónus por Presença"], abel.Bonuses!.Select(b => b.Name));
        Assert.Equal("250 R$", abel.Bonuses![1].Value);
        Assert.Null(abel.Bonuses[1].Info);
        Assert.Null(abel.Bonuses[1].Disabled);
        var release = abel.Clauses!.Single(c => c.Name.StartsWith("Cláusula de Rescisão", StringComparison.Ordinal));
        Assert.Equal("165m R$", release.Value);
        Assert.Equal("30.000 R$ após 10 assistências para o campeonato na época em curso", abel.Clauses![0].Info);
        Assert.Contains(game.Handler.Paths, p => HttpUtility.UrlDecode(p).StartsWith("/squad", StringComparison.Ordinal)
            && HttpUtility.UrlDecode(p).Contains("FullContract.ContractClauses", StringComparison.Ordinal));

        var report = (await new TransferStatusService(Client(game)).GetTransferStatusAsync(6)).Value;
        var expiring = report.ExpiringContracts.Single(c => c.Name == "Abel");
        Assert.Equal("Jogador Excedentário", expiring.SquadStatus);
        Assert.Equal("Adiar decisão", expiring.RenewalAdvice);
        Assert.Equal(1502, expiring.Wage!.Amount);
        Assert.Equal(2, expiring.Clauses!.Count);
        Assert.Equal(2, expiring.Bonuses!.Count);
    }

    [Fact]
    public async Task A_player_without_the_renewal_fields_has_them_absent_not_empty()
    {
        var situation = await Client(new FakeGame()).GetSituationAsync();

        var abel = situation.Players.Single(p => p.Name == "Abel");
        Assert.Null(abel.Bonuses);
        Assert.Null(abel.Clauses);
        Assert.Null(abel.SquadStatus);
        Assert.Null(abel.Wage);
    }

    [Fact]
    public void The_response_carries_the_offer_id_answers_terms_and_the_renewal_fields()
    {
        var report = new TransferStatusReport
        {
            IncomingOffers =
            [
                new TransferOffer
                {
                    Source = "transferActivity", OfferId = 7, CanAccept = true, CanStall = false,
                    Terms = new TransferOfferTerms { Clauses = ["Final de Época"], Summary = "1 cláusula" }
                }
            ],
            ExpiringContracts =
            [
                new ExpiringContract
                {
                    PlayerId = 1, Name = "A", EndDate = "2029-01-01", SquadStatus = "Titular Regular", RenewalAdvice = "Propor Contrato",
                    Clauses = [new ContractAddOn { Name = "Cláusula", Value = "1m R$" }]
                }
            ]
        };

        var response = report.Adapt<FootballManager.Api.Responses.Transfers.TransferStatusResponse>();

        var offer = response.IncomingOffers.Single();
        Assert.Equal(7, offer.OfferId);
        Assert.True(offer.CanAccept);
        Assert.Equal(["Final de Época"], offer.Terms!.Clauses);
        var expiring = response.ExpiringContracts.Single();
        Assert.Equal("Titular Regular", expiring.SquadStatus);
        Assert.Equal("Propor Contrato", expiring.RenewalAdvice);
        Assert.Equal("1m R$", expiring.Clauses!.Single().Value);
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
        Assert.Contains(report.ExpiringContracts, c => c.Name == "Abel" && c.MonthsLeft == 5);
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
                IncomingOffers = [new TransferOffer { PlayerName = "Abel", Source = "squadList", Club = new TransferClub { Id = 1, Name = "Cartaginés" } }]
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
