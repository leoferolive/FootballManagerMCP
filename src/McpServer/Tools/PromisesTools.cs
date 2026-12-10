using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class PromisesTools
{
    [McpServerTool(Name = "get_player_promises", Title = "Promises and player concerns", ReadOnly = true, OpenWorld = false)]
    [Description("List the promises the user's manager has made and what the squad's players are unhappy about, from their running " +
                 "Football Manager 27 save, read live from the game, changing nothing. promises: every active promise the game " +
                 "lists on the manager's promises screen, each with recipient {id, name, isPlayer} (the player it was made to, " +
                 "matching get_squad's id; isPlayer false is another person, such as the manager of a club lending a player, or the board), " +
                 "title and description (the game's words, in the game's language), startDate and endDate (the deadline, yyyy-MM-dd), " +
                 "daysRemaining, timePassedPercent (0-100 of the promise's period), timeLeft (the game's text), status (the game's own sentence " +
                 "about how the recipient feels about the promise so far: the reliable reading of whether it is being kept; " +
                 "read it, do not guess from numbers), active, and a target {title, progress, current, goal} when the promise has a measurable " +
                 "goal (such as a number of appearances). progressFlag and statusIcon are the game's raw numbers whose meaning isn't confirmed " +
                 "(seen: flags 3 and 5, icons 0 and 1, all on promises being kept): don't turn them into kept/broken/at risk; use status, " +
                 "daysRemaining and the target. get_squad's PlayerWaitingOnPromiseForHappiness only flags a player; this gives the " +
                 "promise itself, with its deadline. A status 'Objectivo definido' (PlayerHasActivePromiseTarget) in get_squad can come " +
                 "without a promise listed here. concerns (with includeConcerns, on by default; concernsRead tells whether it was read): only squad " +
                 "players with a reason to be unhappy, each with id, name, reasons (the game's own list of what he is unhappy about, in its " +
                 "language, often tagged such as '(Pediu para sair)', '(Questão Menor)') and areas (playingTime, club, management, " +
                 "treatment: only those not at 0, with severity - positive is more worried, 5 has asked to leave, a negative is below " +
                 "neutral, not a stable scale - and the game's sentence without markup). Players with nothing to complain about are not listed. " +
                 "With includeCompleted the promises the game lists as completed come too, with active false (not yet seen with " +
                 "any: the list was empty on the test save). Cost: one game read of the promises (about 0.5 KB of answer each) and, for the concerns, " +
                 "one of the whole squad (the game's raw reply for 40 players is about 110 KB; what comes back is a few KB, one entry per unhappy player), " +
                 "so a moment longer; includeConcerns=false skips the squad read. If one read can't be done the other still comes back, with a warning. " +
                 "Talking to players and making promises is not supported yet. Returns an error when the game isn't running or no save is loaded.")]
    public static async Task<string> GetPlayerPromises(
        IHttpClientFactory httpFactory,
        [Description("Also the promises the game lists as completed (active=false). Off by default.")]
        bool includeCompleted = false,
        [Description("Also read each squad player's concerns (one read of the whole squad). On by default; false skips it.")]
        bool includeConcerns = true,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var query = $"includeCompleted={includeCompleted.ToString().ToLowerInvariant()}" +
                    $"&includeConcerns={includeConcerns.ToString().ToLowerInvariant()}";
        var response = await http.GetAsync($"/api/v1/club/promises?{query}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
