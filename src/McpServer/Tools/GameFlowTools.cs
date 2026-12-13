using System.ComponentModel;
using System.Net.Http.Json;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class GameFlowTools
{
    [McpServerTool(Name = "continue_game", Title = "Continue the game", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Advance the user's Football Manager 27 save by pressing the Continue button, as their clicks would, and " +
                 "stop at anything that needs their attention. It is NOT undoable: the game can only go back by reloading " +
                 "a save, and the game's autosave may overwrite the earlier state, so only apply once the user has agreed. " +
                 "It presses once, waits for the game to finish processing (never pressing twice without seeing the first " +
                 "click take effect and the game to be idle in two reads), reads, and decides again, up to maxPresses. " +
                 "It stops BEFORE pressing when: a match is being played or its flow is on screen; it is the user's MATCH " +
                 "DAY (the game's date is the next fixture's date) or the pre-match screens (tactics, submit team) are open - " +
                 "it never enters a match, play that in the game (from the eve it does press, and stops on match day); a " +
                 "message needs an answer (MustRespond: answer it in the game or with reply_to_message); a new unread " +
                 "message arrived (with until=next_event and until=date; until=next_match does not stop for ordinary new " +
                 "messages); the state is NeedAction or any state it doesn't know to be safe; the game doesn't answer " +
                 "something it needs to be sure; or the cap or target is reached. until=next_step presses exactly once " +
                 "(from the eve the click leads to match day, and the dry run says so); until=date goes up to date " +
                 "(yyyy-MM-dd, at most 60 days ahead) as a ceiling. Messages unread before it began don't stop it, but a " +
                 "click may open them and mark them read. " +
                 "With the next match today or tomorrow (where the run ends, or the dry run starts) it reads the starting eleven once and, " +
                 "when it is empty or incomplete (the game clears it after some matches), puts a warning in warnings (it never stops for it): " +
                 "tell the user and re-apply the lineup with set_tactic before the match. " +
                 "The answer has before and after (date, Continue state, unread messages, mustRespond, next match), " +
                 "presses, stoppedBecause (a name like NewMessage, MustRespond, MatchDay, MatchFlow, " +
                 "UnknownState, NoEffect, ProcessingTimeout, MaxPresses, TargetDate) with stopDetail, the newMessages " +
                 "that arrived (oldest first; read the rest with get_inbox) and the results of the user's matches played " +
                 "meanwhile. By default a dry run: it presses nothing and says whether it would press and where it would " +
                 "stop; show the user that plan, and say that advancing can't be undone. If the game is busy or in the " +
                 "match flow it says so and returns no planToken. Refused when no save is loaded or a match is being " +
                 "played; applying needs the planToken always. In Fixtures and Results the first click may only open the day's screen (no change shown): that counts as " +
                 "opening it and one more click follows, once in a row, both counted in presses and maxPresses. Any other click that shows no effect, a second silent one there, or a game still processing at the deadline stops the run without " +
                 "pressing again: check get_game_status before calling again. " +
                 WriteReports.ResultNote + PlanTokenQuery.ApplyNote)]
    public static async Task<string> ContinueGame(
        IHttpClientFactory httpFactory,
        [Description("How far to go: next_step (one click), next_event (the default: until a new message, an answer needed, " +
                     "an unknown state, or match day), next_match (until match day, ignoring ordinary new messages) or date.")]
        string until = "next_event",
        [Description("Only with until=date: the day to go up to, yyyy-MM-dd, at most 60 days after the game's date.")]
        string? date = null,
        [Description("The cap on clicks, 1 to 100 (30 by default). Each click may pass several days.")]
        int? maxPresses = null,
        [Description("False (the default) only checks. True advances the game: only once the user has agreed.")]
        bool apply = false,
        [Description(PlanTokenQuery.ArgumentDescription)]
        string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var response = await http.PostAsJsonAsync(
            $"/api/v1/game/continue?{PlanTokenQuery.Of(apply, planToken)}",
            new { until, date, maxPresses }, cancellationToken);

        return await response.ReadWriteReportOrError("get_game_status", cancellationToken);
    }
}
