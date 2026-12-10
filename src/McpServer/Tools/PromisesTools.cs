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
                 "without a promise listed here. concerns (with includeConcerns, on by default; concernsRead tells whether it was read): squad players with a reason the game gives " +
                 "or an area it rates above neutral, each with id, name, reasons (the game's own list of what he is unhappy about, in its " +
                 "language, often tagged such as '(Pediu para sair)') and areas (playingTime, club, management, treatment: those the game doesn't " +
                 "rate neutral, in either direction, with severity and the game's sentence without markup). severity is a raw number: 0 is neutral and " +
                 "the rest isn't confirmed (seen: 1 worried, 2 supporting a team-mate, 5 asked to leave, but also -2 dissatisfied and -3 to -5 content to " +
                 "radiant), so read the description, never the sign. A player whose only signal is a negative level and no reason is not listed. " +
                 "With includeCompleted the promises the game lists as completed come too, with active false (not yet seen with " +
                 "any: the list was empty on the test save). Cost: one game read of the promises and, for the concerns, one of the whole squad " +
                 "(about 45 KB raw from the game, a few KB back), so a moment longer; includeConcerns=false skips it. If the squad or " +
                 "completed read can't be done the rest still comes back, with a warning. " +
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
