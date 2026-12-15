using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentResults;
using FootballManager.Api.Extensions;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Messages;
using FootballManager.Domain.Status;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Constants;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

/// <summary>
/// Answering inbox messages (reply_to_message) and the answers get_inbox lists for the message open in the game: the
/// card reader against the plugin's /message-card answer (Fixtures/Inbox), the service's checks and steps with a fake
/// client, the client's plugin calls, and the endpoint's plan token.
/// </summary>
public class InboxReplyTests
{
    static InboxReplyTests()
    {
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
    }

    private const int Open = 1900131;

    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(SourcePath())!, "Fixtures", "Inbox", name), System.Text.Encoding.UTF8);

    private static string SourcePath([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    private static MessageReplyOption Option(int index, string label, bool supported = true, bool disabled = false) => new()
    {
        Index = index,
        Label = label,
        IsSupported = supported,
        NotSupported = supported ? null : "it opens a dialog in the game",
        IsDisabled = disabled,
        ResponseId = 3,
        ResponseValue = index + 1
    };

    // ---- the card reader

    [Fact]
    public void The_open_card_is_read_with_its_answers_once_and_in_order()
    {
        var card = MessageCardReader.Read(JsonDocument.Parse(Fixture("message-card-open.json")).RootElement)!;

        Assert.Equal(Open, card.MessageId);
        Assert.Equal(2, card.Options.Count);

        var plain = card.Options[0];
        Assert.Equal("Adicionar jogadores à Lista de Sem Interesse", plain.Label);
        Assert.Equal(0, plain.Index);
        Assert.True(plain.IsSupported);
        Assert.True(plain.IsRecommended);
        Assert.False(plain.IsDisabled);
        Assert.Equal((3, 1, 0u), (plain.ResponseId, plain.ResponseValue, plain.ActionId));

        var dialog = card.Options[1];
        Assert.Equal(1, dialog.Index);
        Assert.False(dialog.IsSupported);
        Assert.Contains("dialog", dialog.NotSupported);
    }

    [Fact]
    public void An_answer_is_classified_by_its_event_and_flags_and_carries_the_games_question()
    {
        const long reply = 777;
        var card = MessageCardReader.Read(JsonDocument.Parse(
            """
            {"open":true,"newsItemId":5,"speakTo":{"ids":{"ID":9}},"actions":{"NpcCount":1,"ActionsForButtonsList":[
              {"ActionTitle":"A","IsSimpleButton":true,"ActionResponseId":1,"ActionResponseValue":1,"Event":777},
              {"ActionTitle":"B","IsSimpleButton":true,"ActionResponseId":1,"ActionResponseValue":2,"Event":12,"IsOpenPanelAction":true},
              {"ActionTitle":"C","ActionResponseId":1,"ActionResponseValue":3,"Event":12,"IsNewsActionButton":true},
              {"ActionTitle":"D","IsSimpleButton":true,"ActionResponseId":1,"ActionResponseValue":4,"Event":12,
               "ConfirmationDialogData":{"Title":"t","Description":"  Hand it over?  "}}]}}
            """).RootElement, reply)!;

        Assert.Equal([AnswerKind.Reply, AnswerKind.OpensScreen, AnswerKind.OpensScreen, AnswerKind.Other], card.Options.Select(o => o.Kind));
        Assert.Equal([null, null, null, "Hand it over?"], card.Options.Select(o => o.Confirmation));
    }

    [Fact]
    public void Without_the_reply_events_number_no_answer_is_taken_for_a_reply()
    {
        var card = MessageCardReader.Read(JsonDocument.Parse(
            """{"open":true,"newsItemId":5,"actions":{"ActionsForButtonsList":[{"ActionTitle":"A","Event":777}]}}""").RootElement)!;

        Assert.Equal(AnswerKind.Other, Assert.Single(card.Options).Kind);
    }

    [Fact]
    public void A_card_that_is_not_open_reads_as_none()
    {
        Assert.Null(MessageCardReader.Read(JsonDocument.Parse("""{"open":false,"note":"No message card is open"}""").RootElement));
    }

    [Fact]
    public void An_answer_that_does_not_show_what_it_sends_is_not_sent()
    {
        var card = MessageCardReader.Read(JsonDocument.Parse(
            """{"open":true,"newsItemId":5,"actions":{"ActionsForDropdown":[{"RowData":{"ActionTitle":"Sim","IsSimpleButton":true}}]}}""").RootElement)!;

        var option = Assert.Single(card.Options);
        Assert.False(option.IsSupported);
        Assert.Contains("response", option.NotSupported);
    }

    [Fact]
    public void Answers_that_carry_data_or_ask_for_confirmation_are_shown_but_not_sent()
    {
        var card = MessageCardReader.Read(JsonDocument.Parse(
            """
            {"open":true,"newsItemId":5,"speakTo":{"ids":{"ID":9}},"actions":{"NpcCount":1,"ActionsForButtonsList":[
              {"ActionTitle":"A","IsSimpleButton":true,"ActionResponseId":1,"ActionResponseValue":1,"ActionData":{"X":1}},
              {"ActionTitle":"B","IsSimpleButton":true,"ActionResponseId":1,"ActionResponseValue":2,"RequiresConfirmation":true},
              {"ActionTitle":"C","IsSimpleButton":true,"ActionResponseId":1,"ActionResponseValue":3,"IsDisabled":true}]}}
            """).RootElement)!;

        Assert.Equal([false, false, true], card.Options.Select(o => o.IsSupported));
        Assert.True(card.Options[2].IsDisabled);
    }

    [Theory]
    [InlineData("""{"ActionTitle":"A","ActionResponseId":1,"ActionResponseValue":1}""", "plain answer button")]
    [InlineData("""{"ActionTitle":"A","IsSimpleButton":false,"ActionResponseId":1,"ActionResponseValue":1}""", "plain answer button")]
    [InlineData("""{"ActionTitle":"A","IsSimpleButton":true,"IsExitButton":true,"ActionResponseId":1,"ActionResponseValue":1}""", "leaves the screen")]
    [InlineData("""{"ActionTitle":"A","IsSimpleButton":true,"IsContinueMatchFlowButton":true,"ActionResponseId":1,"ActionResponseValue":1}""", "continues the game")]
    [InlineData("""{"ActionTitle":"A","IsSimpleButton":true,"ConfirmationStrings":{"Title":"?"},"ActionResponseId":1,"ActionResponseValue":1}""", "confirm")]
    [InlineData("""{"ActionTitle":"A","IsSimpleButton":true,"ResponseActionId":12,"ActionResponseId":1,"ActionResponseValue":1}""", "another action")]
    [InlineData("""{"ActionTitle":"A","IsSimpleButton":true,"DynamicCardId":7,"ActionResponseId":1,"ActionResponseValue":1}""", "opens a card")]
    public void Only_an_answer_known_to_be_a_plain_button_is_sent(string row, string reason)
    {
        var card = MessageCardReader.Read(JsonDocument.Parse(
            """{"open":true,"newsItemId":5,"actions":{"ActionsForButtonsList":[""" + row + "]}}").RootElement)!;

        var option = Assert.Single(card.Options);
        Assert.False(option.IsSupported);
        Assert.Contains(reason, option.NotSupported);
    }

    [Fact]
    public void A_plain_button_with_the_game_s_neutral_values_is_sent()
    {
        var card = MessageCardReader.Read(JsonDocument.Parse(
            """{"open":true,"newsItemId":5,"speakTo":{"ids":{"ID":9}},"actions":{"NpcCount":1,"ActionsForButtonsList":[{"ActionTitle":"A","IsSimpleButton":true,"ResponseActionId":-1,"DynamicCardId":-1,"ActionResponseId":1,"ActionResponseValue":1}]}}""").RootElement)!;

        Assert.True(Assert.Single(card.Options).IsSupported);
    }

    private static MessageReplyOption ReadOne(string row, string cardFields = "\"speakTo\":{\"ids\":{\"ID\":9}},", string actionsFields = "\"NpcCount\":1,") =>
        Assert.Single(MessageCardReader.Read(JsonDocument.Parse(
            "{\"open\":true,\"newsItemId\":5," + cardFields + "\"actions\":{" + actionsFields + "\"ActionsForButtonsList\":[" + row + "]}}").RootElement)!.Options);

    private const string Plain = "\"ActionTitle\":\"A\",\"IsSimpleButton\":true,\"ActionResponseId\":1,\"ActionResponseValue\":1";

    [Fact]
    public void An_action_id_above_int_max_is_read_whole()
    {
        var option = ReadOne("{" + Plain + ",\"ActionID\":3000000000}");

        Assert.True(option.IsSupported);
        Assert.Equal(3000000000u, option.ActionId);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("4294967296")]
    [InlineData("1.5")]
    [InlineData("\"7\"")]
    public void An_action_id_that_is_present_but_unreadable_is_not_sent(string value)
    {
        var option = ReadOne("{" + Plain + ",\"ActionID\":" + value + "}");

        Assert.False(option.IsSupported);
        Assert.Contains("action id", option.NotSupported);
    }

    [Fact]
    public void An_ambiguous_card_reads_as_a_problem_with_the_plugins_note()
    {
        var card = MessageCardReader.Read(JsonDocument.Parse(
            """{"open":false,"ambiguous":true,"note":"More than one message card is open: close the others in the game."}""").RootElement)!;

        Assert.Equal("More than one message card is open: close the others in the game.", card.Problem);
        Assert.Empty(card.Options);
    }

    [Fact]
    public void A_card_without_ids_or_a_single_recipient_is_not_sent()
    {
        var noId = ReadOne("{" + Plain + "}", cardFields: "");
        var noCount = ReadOne("{" + Plain + "}", actionsFields: "");
        var two = ReadOne("{" + Plain + "}", actionsFields: "\"NpcCount\":2,");

        Assert.All(new[] { noId, noCount, two }, option => Assert.False(option.IsSupported));
        Assert.Contains("no id", noId.NotSupported);
        Assert.Contains("exactly one person", noCount.NotSupported);
    }

    [Fact]
    public async Task An_ambiguous_open_card_refuses_the_reply_with_the_real_note()
    {
        _game.GetOpenMessageCardAsync(default).ReturnsForAnyArgs(new OpenMessageCard { Problem = "More than one message card is open." });

        var result = await Service().ReplyAsync(Open, "0", apply: true);

        var message = Message(result);
        Assert.Contains("More than one message card is open.", message);
        Assert.DoesNotContain("No message is open", message);
        await _game.DidNotReceiveWithAnyArgs().ReplyAsync(default, default!, default);
    }

    [Fact]
    public async Task An_ambiguous_open_card_is_warned_about_on_the_inbox()
    {
        InboxHolds(Open);
        _game.GetOpenMessageCardAsync(default).ReturnsForAnyArgs(new OpenMessageCard { Problem = "More than one message card is open." });

        var inbox = (await Service().GetInboxAsync(includeReplies: true)).Value;

        Assert.Contains("More than one message card is open.", Assert.Single(inbox.Warnings!));
        Assert.False(inbox.Messages[0].IsOpen);
    }

    [Fact]
    public void The_card_is_identified_by_its_speakto_ids()
    {
        var card = MessageCardReader.Read(JsonDocument.Parse(Fixture("message-card-open.json")).RootElement)!;

        Assert.Contains("1731802697", card.CardId);
    }

    [Fact]
    public void Answers_the_plugin_could_not_read_whole_are_not_sent()
    {
        var card = MessageCardReader.Read(JsonDocument.Parse(
            """{"open":true,"newsItemId":5,"actionsTruncated":true,"actions":{"ActionsForButtonsList":[{"ActionTitle":"A","IsSimpleButton":true,"ActionResponseId":1,"ActionResponseValue":1}]}}""").RootElement)!;

        Assert.False(Assert.Single(card.Options).IsSupported);
    }

    // ---- get_inbox with includeReplies

    private readonly IInboxGameClient _game = Substitute.For<IInboxGameClient>();

    private InboxService Service() => new(_game, null, TimeSpan.FromMilliseconds(1));

    private void InboxHolds(params int[] ids) =>
        _game.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs(
            new Inbox { Messages = ids.Select(id => new InboxMessage { Id = id, Title = $"m{id}" }).ToList(), Total = ids.Length });

    [Fact]
    public async Task The_open_message_carries_its_answers_and_the_others_do_not()
    {
        InboxHolds(Open, 5);
        _game.GetOpenMessageCardAsync(default).ReturnsForAnyArgs(new OpenMessageCard { MessageId = Open, Options = [Option(0, "Sim")] });

        var inbox = (await Service().GetInboxAsync(includeReplies: true)).Value;

        Assert.True(inbox.Messages[0].IsOpen);
        Assert.Equal("Sim", Assert.Single(inbox.Messages[0].ReplyOptions!).Label);
        Assert.False(inbox.Messages[1].IsOpen);
        Assert.Null(inbox.Messages[1].ReplyOptions);
        Assert.Null(inbox.Warnings);
    }

    [Fact]
    public async Task Answers_are_not_read_unless_asked_for()
    {
        InboxHolds(Open);

        await Service().GetInboxAsync();

        await _game.DidNotReceiveWithAnyArgs().GetOpenMessageCardAsync(default);
    }

    [Fact]
    public async Task No_open_message_is_a_warning_telling_to_open_it()
    {
        InboxHolds(Open);
        _game.GetOpenMessageCardAsync(default).ReturnsForAnyArgs((OpenMessageCard?)null);

        var inbox = (await Service().GetInboxAsync(includeReplies: true)).Value;

        Assert.Contains("Open the message in the game", Assert.Single(inbox.Warnings!));
    }

    [Fact]
    public async Task An_open_message_off_the_page_is_named_with_its_answers_in_a_warning()
    {
        InboxHolds(5);
        _game.GetOpenMessageCardAsync(default).ReturnsForAnyArgs(new OpenMessageCard { MessageId = Open, Options = [Option(0, "Sim")] });

        var inbox = (await Service().GetInboxAsync(includeReplies: true)).Value;

        Assert.Contains($"{Open}", Assert.Single(inbox.Warnings!));
        Assert.Contains("0: Sim", inbox.Warnings![0]);
    }

    [Fact]
    public async Task An_old_plugin_is_a_warning_on_the_inbox_not_an_error()
    {
        InboxHolds(Open);
        _game.GetOpenMessageCardAsync(default).ReturnsForAnyArgs<Task<OpenMessageCard?>>(_ => throw new GameIncompatibleException("update the plugin"));

        var result = await Service().GetInboxAsync(includeReplies: true);

        Assert.True(result.IsSuccess);
        Assert.Contains("update the plugin", result.Value.Warnings![0]);
    }

    // ---- reply_to_message: the checks

    private void CardOpen(params MessageReplyOption[] options) =>
        _game.GetOpenMessageCardAsync(default).ReturnsForAnyArgs(new OpenMessageCard { MessageId = Open, Options = [.. options] });

    private void MessageIs(bool canReply = true, bool hasReplied = false, string? latest = null) =>
        _game.GetMessageAsync(default, default).ReturnsForAnyArgs(
            new InboxMessage { Id = Open, Title = "Jogadores retirados", CanReply = canReply, HasReplied = hasReplied, LatestResponse = latest });

    private static string Message(Result<MessageReplyChange> result) =>
        Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single();

    [Fact]
    public async Task Nothing_open_in_the_game_sends_nothing_and_says_to_open_the_message()
    {
        _game.GetOpenMessageCardAsync(default).ReturnsForAnyArgs((OpenMessageCard?)null);

        var result = await Service().ReplyAsync(Open, "0", apply: true);

        Assert.Contains("open message 1900131 in the game", Message(result));
        await _game.DidNotReceiveWithAnyArgs().ReplyAsync(default, default!, default);
    }

    [Fact]
    public async Task Another_message_open_is_named_and_nothing_is_sent()
    {
        _game.GetOpenMessageCardAsync(default).ReturnsForAnyArgs(new OpenMessageCard { MessageId = 77, Options = [Option(0, "Sim")] });

        var result = await Service().ReplyAsync(Open, "0", apply: true);

        Assert.Contains("open in the game is 77", Message(result));
        await _game.DidNotReceiveWithAnyArgs().ReplyAsync(default, default!, default);
    }

    [Fact]
    public async Task An_option_the_card_lacks_lists_the_ones_it_has()
    {
        CardOpen(Option(0, "Sim"), Option(1, "Não"));

        var result = await Service().ReplyAsync(Open, "Talvez", apply: false);

        Assert.Contains("0: Sim; 1: Não", Message(result));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("não")]
    [InlineData("  NÃO ")]
    public async Task An_answer_is_picked_by_index_or_by_exact_label(string option)
    {
        CardOpen(Option(0, "Sim"), Option(1, "Não"));
        MessageIs();

        var change = (await Service().ReplyAsync(Open, option, apply: false)).Value;

        Assert.Equal("Não", change.Chosen.Label);
    }

    [Fact]
    public async Task A_disabled_answer_is_refused()
    {
        CardOpen(Option(0, "Sim", disabled: true));

        Assert.Contains("greys out", Message(await Service().ReplyAsync(Open, "0", apply: false)));
    }

    [Fact]
    public async Task An_answer_that_opens_a_dialog_is_not_supported_and_says_why()
    {
        CardOpen(Option(0, "Sim"), Option(1, "Negociar", supported: false));

        var message = Message(await Service().ReplyAsync(Open, "Negociar", apply: true));

        Assert.Contains("isn't supported yet", message);
        Assert.Contains("dialog", message);
        await _game.DidNotReceiveWithAnyArgs().ReplyAsync(default, default!, default);
    }

    [Fact]
    public async Task A_message_the_game_takes_no_answer_to_is_refused()
    {
        CardOpen(Option(0, "Sim"));
        MessageIs(canReply: false, hasReplied: true);

        Assert.Contains("canReply is false", Message(await Service().ReplyAsync(Open, "0", apply: true)));
        await _game.DidNotReceiveWithAnyArgs().ReplyAsync(default, default!, default);
    }

    [Fact]
    public async Task A_message_the_inbox_read_does_not_reach_is_refused_and_nothing_is_sent()
    {
        CardOpen(Option(0, "Sim"));
        _game.GetMessageAsync(default, default).ReturnsForAnyArgs((InboxMessage?)null);

        Assert.Contains("isn't among the newest", Message(await Service().ReplyAsync(Open, "0", apply: true)));
        await _game.DidNotReceiveWithAnyArgs().ReplyAsync(default, default!, default);
    }

    [Fact]
    public async Task A_missing_option_is_refused()
    {
        var result = await Service().ReplyAsync(Open, " ", apply: false);

        Assert.Equal("option", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
    }

    // ---- reply_to_message: the steps

    [Fact]
    public async Task A_dry_run_plans_one_step_and_sends_nothing()
    {
        CardOpen(Option(0, "Sim"));
        MessageIs();

        var change = (await Service().ReplyAsync(Open, "Sim", apply: false)).Value;

        Assert.False(change.Applied);
        Assert.Equal("1 Planned", change.Summary);
        Assert.Equal("Jogadores retirados", change.Title);
        Assert.StartsWith($"{Open}:Sim|3|1|0|", change.StepKey);
        await _game.DidNotReceiveWithAnyArgs().ReplyAsync(default, default!, default);
    }

    [Fact]
    public async Task A_dry_run_carries_the_plugins_description_of_the_event()
    {
        CardOpen(Option(0, "Sim"));
        MessageIs();
        var wire = JsonDocument.Parse("""{"event":"EventFmxNewsResponseAction","dryRun":true}""").RootElement.Clone();
        _game.PlanReplyAsync(default, default!, default).ReturnsForAnyArgs(Task.FromResult<JsonElement?>(wire));

        var change = (await Service().ReplyAsync(Open, "Sim", apply: false)).Value;

        Assert.Equal("EventFmxNewsResponseAction", change.WirePlan!.Value.GetProperty("event").GetString());
        await _game.DidNotReceiveWithAnyArgs().ReplyAsync(default, default!, default);
    }

    [Fact]
    public async Task An_apply_whose_step_is_not_the_one_planned_sends_nothing()
    {
        CardOpen(Option(0, "Sim"));
        MessageIs();

        var result = await Service().ReplyAsync(Open, "0", apply: true, planMatches: _ => false);

        Assert.IsType<PlanChangedError>(result.Errors.Single());
        await _game.DidNotReceiveWithAnyArgs().ReplyAsync(default, default!, default);
    }

    [Fact]
    public async Task An_applied_answer_is_confirmed_by_reading_the_message_back()
    {
        CardOpen(Option(0, "Sim"));
        _game.GetMessageAsync(default, default).ReturnsForAnyArgs(
            new InboxMessage { Id = Open, Title = "t", CanReply = true },
            new InboxMessage { Id = Open, Title = "t", CanReply = true },
            new InboxMessage { Id = Open, Title = "t", CanReply = true, HasReplied = true, LatestResponse = "Conforme solicitado." });

        var change = (await Service().ReplyAsync(Open, "0", apply: true)).Value;

        Assert.Equal("1 Done", change.Summary);
        Assert.True(change.HasReplied);
        Assert.Equal("Conforme solicitado.", change.LatestResponse);
        await _game.Received(1).ReplyAsync(Open, Arg.Is<MessageReplyOption>(o => o.ResponseId == 3 && o.ResponseValue == 1), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_message_answered_again_is_done_only_when_the_answer_changes()
    {
        CardOpen(Option(0, "Sim"));
        _game.GetMessageAsync(default, default).ReturnsForAnyArgs(
            new InboxMessage { Id = Open, Title = "t", CanReply = true, HasReplied = true, LatestResponse = "Antes." },
            new InboxMessage { Id = Open, Title = "t", CanReply = true, HasReplied = true, LatestResponse = "Antes." },
            new InboxMessage { Id = Open, Title = "t", CanReply = true, HasReplied = true, LatestResponse = "Depois." });

        var change = (await Service().ReplyAsync(Open, "0", apply: true)).Value;

        Assert.Equal("1 Done", change.Summary);
        Assert.Equal("Depois.", change.LatestResponse);
    }

    [Fact]
    public async Task A_message_the_game_never_shows_answered_is_unknown_not_failed()
    {
        CardOpen(Option(0, "Sim"));
        MessageIs();

        var change = (await Service().ReplyAsync(Open, "0", apply: true)).Value;

        Assert.Equal("1 Unknown", change.Summary);
        Assert.Contains("check it in the game", Assert.Single(change.Notes));
    }

    [Fact]
    public async Task A_refusal_by_the_game_is_a_failed_step_with_nothing_sent()
    {
        CardOpen(Option(0, "Sim"));
        MessageIs();
        _game.ReplyAsync(default, default!, default).ThrowsAsyncForAnyArgs(new GameRejectedException("The game is in the match flow."));

        var change = (await Service().ReplyAsync(Open, "0", apply: true)).Value;

        Assert.Equal("1 Failed", change.Summary);
        Assert.Contains("match flow", change.Notes[0]);
    }

    [Fact]
    public async Task A_game_that_stops_answering_after_sending_is_unknown()
    {
        CardOpen(Option(0, "Sim"));
        MessageIs();
        _game.ReplyAsync(default, default!, default).ThrowsAsyncForAnyArgs(new GameUnavailableException("timed out"));

        var change = (await Service().ReplyAsync(Open, "0", apply: true)).Value;

        Assert.Equal("1 Unknown", change.Summary);
    }

    [Fact]
    public async Task A_request_cancelled_before_sending_sends_nothing()
    {
        CardOpen(Option(0, "Sim"));
        MessageIs();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Service().ReplyAsync(Open, "0", apply: true, cancelled.Token));
        await _game.DidNotReceiveWithAnyArgs().ReplyAsync(default, default!, default);
    }

    // ---- the client against the plugin

    private static (InboxBridgeClient Client, RouteHandler Handler) Plugin(Func<string, string> answer, Func<string, HttpStatusCode>? status = null)
    {
        var handler = new RouteHandler(answer, status);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        var ids = new GameIds(bridge, new ResolvedIdsCache(), NullLogger<GameIds>.Instance, TimeProvider.System);

        return (new InboxBridgeClient(bridge, ids), handler);
    }

    [Fact]
    public async Task The_client_reads_the_open_card_from_the_plugin()
    {
        var (client, handler) = Plugin(_ => Fixture("message-card-open.json"));

        var card = await client.GetOpenMessageCardAsync();

        Assert.Equal(Open, card!.MessageId);
        Assert.Contains("reply event", card.Note);
        Assert.StartsWith("/message-card", handler.Paths.Single(path => path.StartsWith("/message-card")));
    }

    [Fact]
    public async Task A_message_is_looked_for_page_by_page_and_none_found_is_null()
    {
        var (client, handler) = Plugin(path => path.Contains("skip=") && path.Contains("HumanPortalFilteredMessages")
            ? """{"count":1,"total":90,"items":[{"values":{"UniqueId":3,"NewsTitleString":"t"}}]}"""
            : """{"values":{"NumberUnreadMessages":0}}""");

        Assert.Null(await client.GetMessageAsync(Open));
        Assert.True(handler.Paths.Count(p => p.Contains("HumanPortalFilteredMessages")) >= 2);
    }

    [Fact]
    public async Task A_dry_run_asks_the_plugin_to_describe_the_event_without_sending_it()
    {
        var (client, handler) = Plugin(_ => """{"event":"EventFmxNewsResponseAction","dryRun":true}""");

        var wire = await client.PlanReplyAsync(Open, Option(0, "Sim"));

        Assert.True(wire!.Value.GetProperty("dryRun").GetBoolean());
        Assert.Contains("dryRun=true", handler.Paths.Single());
        Assert.DoesNotContain(handler.Requests, r => r.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task A_plugin_without_the_card_endpoint_is_refused_with_a_message_to_update_it()
    {
        var (client, _) = Plugin(_ => "Unknown endpoint.", _ => HttpStatusCode.NotFound);

        var exception = await Assert.ThrowsAsync<GameIncompatibleException>(() => client.GetOpenMessageCardAsync());

        Assert.Contains("update/rebuild the plugin", exception.Message);
    }

    [Fact]
    public async Task The_answer_is_sent_to_the_plugin_as_a_guarded_write_naming_the_message_and_the_response()
    {
        var (client, handler) = Plugin(path =>
            path.StartsWith("/write-check") ? """{"allowed":true,"date":"2028-07-17"}""" : "{}");

        await client.ReplyAsync(Open, Option(0, "Sim"));

        var path = handler.Paths.Single(p => p.StartsWith("/reply-message"));
        Assert.Contains("newsItemId=1900131", path);
        Assert.Contains("responseId=3", path);
        Assert.Contains("responseValue=1", path);
        Assert.Contains("confirm=true", path);
        Assert.Contains("expectDate=2028-07-17", path);
        Assert.Contains(handler.Requests, r => r.Method == HttpMethod.Post && r.Headers.ContainsKey("X-MCPFM-Write"));
    }

    [Fact]
    public async Task The_answer_is_refused_by_an_old_plugin_with_a_message_to_update_it()
    {
        var (client, _) = Plugin(
            path => path.StartsWith("/write-check") ? """{"allowed":true,"date":"2028-07-17"}""" : "Unknown endpoint.",
            path => path.StartsWith("/reply-message") ? HttpStatusCode.NotFound : HttpStatusCode.OK);

        await Assert.ThrowsAsync<GameIncompatibleException>(() => client.ReplyAsync(Open, Option(0, "Sim")));
    }

    // ---- the endpoint: dry run, token, apply

    private sealed class Rig : IAsyncDisposable
    {
        private readonly WebApplicationFactory<Program> _factory;

        public Rig()
        {
            var status = Substitute.For<IStatusGameClient>();
            status.ReadAsync(default).ReturnsForAnyArgs(Task.FromResult(new GameReadings
            {
                Date = new DateOnly(2028, 7, 17),
                Save = new SaveStatus { Loaded = true, Name = "Copy", IsInvestigationSave = false },
                Team = "Real Vilanova"
            }));

            Inbox.ReplyAsync(default, default!, default, default, default).ReturnsForAnyArgs(call =>
            {
                var applied = call.ArgAt<bool>(2);
                var asked = call.ArgAt<string>(1);
                var chosen = int.TryParse(asked, out var index) ? Labels[index] : asked;
                var key = $"{Open}:{chosen}|3|1|0|{CardId}";

                if (applied && call.ArgAt<Func<string, bool>?>(4) is { } matches && !matches(key))
                {
                    return Result.Fail<MessageReplyChange>(new PlanChangedError("The answer changed."));
                }

                return Result.Ok(new MessageReplyChange
                {
                    Applied = applied,
                    Done = applied,
                    HasReplied = applied,
                    LatestResponse = applied ? "Conforme solicitado." : null,
                    MessageId = Open,
                    Title = "Jogadores retirados",
                    Chosen = Option(0, chosen),
                    Options = [Option(0, chosen)],
                    StepKey = key
                });
            });

            _factory = new ApiFactory().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("PlanTokens:Required", "true");
                builder.ConfigureTestServices(services =>
                {
                    services.AddScoped(_ => status);
                    services.AddScoped(_ => Substitute.For<ITacticEditorGameClient>());
                    services.AddScoped(_ => Substitute.For<ITrainingGameClient>());
                    services.AddScoped(_ => Inbox);
                });
            });

            Client = _factory.CreateClient();
            Client.DefaultRequestHeaders.Add(RequireMcpClientForWrites.HeaderName, RequireMcpClientForWrites.HeaderValue);
        }

        public IInboxService Inbox { get; } = Substitute.For<IInboxService>();

        // The labels of the card's answers in the order the game lists them now.
        public string[] Labels { get; set; } = ["Sim", "Não"];

        // The id of the card open in the game now (the same message may be reopened as another card).
        public string CardId { get; set; } = "card";
        public HttpClient Client { get; }

        public async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(string url, object body)
        {
            using var response = await Client.PostAsJsonAsync(url, body);
            return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone());
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await _factory.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_dry_run_answers_with_a_plan_token_and_applying_needs_it()
    {
        await using var rig = new Rig();
        var body = new { messageId = Open, option = "Sim" };

        var (status, dry) = await rig.PostAsync("/api/v1/inbox/reply", body);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("1 Planned", dry.GetProperty("summary").GetString());
        Assert.Equal("Sim", dry.GetProperty("chosen").GetProperty("label").GetString());
        var token = dry.GetProperty("planToken").GetString()!;

        var (noToken, problem) = await rig.PostAsync("/api/v1/inbox/reply?apply=true", body);
        Assert.Equal(HttpStatusCode.BadRequest, noToken);
        Assert.Contains("planToken", problem.GetRawText());
        await rig.Inbox.DidNotReceive().ReplyAsync(Arg.Any<int>(), Arg.Any<string>(), true, Arg.Any<CancellationToken>(), Arg.Any<Func<string, bool>?>());

        var (applied, done) = await rig.PostAsync($"/api/v1/inbox/reply?apply=true&planToken={Uri.EscapeDataString(token)}", body);
        Assert.Equal(HttpStatusCode.OK, applied);
        Assert.Equal("1 Done", done.GetProperty("summary").GetString());
        Assert.Equal("Conforme solicitado.", done.GetProperty("latestResponse").GetString());
        Assert.False(done.TryGetProperty("planToken", out _));
    }

    [Fact]
    public async Task A_token_does_not_apply_a_different_option()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/inbox/reply", new { messageId = Open, option = "Sim" });

        var (status, _) = await rig.PostAsync(
            $"/api/v1/inbox/reply?apply=true&planToken={Uri.EscapeDataString(dry.GetProperty("planToken").GetString()!)}",
            new { messageId = Open, option = "Não" });

        Assert.Equal(HttpStatusCode.Conflict, status);
    }

    [Fact]
    public async Task A_token_for_an_index_does_not_apply_when_the_options_were_reordered()
    {
        await using var rig = new Rig();
        var body = new { messageId = Open, option = "0" };
        var (_, dry) = await rig.PostAsync("/api/v1/inbox/reply", body);

        // The card was rebuilt with its answers in another order: "0" now means another answer.
        rig.Labels = ["Não", "Sim"];

        var (status, problem) = await rig.PostAsync(
            $"/api/v1/inbox/reply?apply=true&planToken={Uri.EscapeDataString(dry.GetProperty("planToken").GetString()!)}", body);

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("no longer matches", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_token_for_an_index_applies_when_the_options_are_unchanged()
    {
        await using var rig = new Rig();
        var body = new { messageId = Open, option = "0" };
        var (_, dry) = await rig.PostAsync("/api/v1/inbox/reply", body);

        var (status, _) = await rig.PostAsync(
            $"/api/v1/inbox/reply?apply=true&planToken={Uri.EscapeDataString(dry.GetProperty("planToken").GetString()!)}", body);

        Assert.Equal(HttpStatusCode.OK, status);
    }

    [Fact]
    public async Task A_token_does_not_apply_when_the_same_message_is_open_as_another_card()
    {
        await using var rig = new Rig();
        var body = new { messageId = Open, option = "Sim" };
        var (_, dry) = await rig.PostAsync("/api/v1/inbox/reply", body);

        rig.CardId = "other-card";

        var (status, _) = await rig.PostAsync(
            $"/api/v1/inbox/reply?apply=true&planToken={Uri.EscapeDataString(dry.GetProperty("planToken").GetString()!)}", body);

        Assert.Equal(HttpStatusCode.Conflict, status);
    }
}
