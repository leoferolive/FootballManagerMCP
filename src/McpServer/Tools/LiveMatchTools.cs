using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class LiveMatchTools
{
    [McpServerTool(Name = "get_live_match", Title = "Live match", ReadOnly = true, OpenWorld = false)]
    [Description("Read the match the user is playing right now from their running Football Manager 27 save, live. " +
                 "Returns the score, the clock (mm:ss, whole minute, added time when the game has announced it) and " +
                 "period (FirstHalf, HalfTime, SecondHalf...), the context (which side the user plays, opponent, " +
                 "competition, stadium, attendance, kick-off, weather, the competition's substitution rules in the " +
                 "game's words), and both sides' players: for each, 'OnPitch' (with the slot's position), 'Bench' " +
                 "(not on yet), 'SubbedOff' or 'SentOff' (his last position when known; on the user's own side the game " +
                 "erases it, so it is the position this server last saw him in on the pitch (in possession), marked " +
                 "positionFrom 'lastSeen' with positionSeenMinute - unknown for a player who left before the first read; " +
                 "then it falls back to the slot of the substitute who came on in his minute ('slotOfSubstitute', unsafe if " +
                 "the substitute changed role) or is left out and marked 'uncertain', with a warning), condition and sharpness, match rating so far, goals, " +
                 "assists, cards, the minute he came on or off, and his numbers (shots, shots on target, xG, passes " +
                 "attempted/completed, key passes, fouls, tackles, interceptions, possession won/lost, corners, " +
                 "distance, saves). Each team also has its numbers summed from its players' (the game keeps no team " +
                 "totals live, so team possession is NOT available: don't quote one) and its cards counted. The " +
                 "'unavailable' list says what can't be read live (possession, the events timeline, the minute of a " +
                 "goal or card, whether the match is paused, who replaced whom, team talk and shouts); " +
                 "don't invent them. The 'tactic' block is the tactic the user's team plays NOW (mentality, the formation " +
                 "in and out of possession, team instructions, the lineup's positions and roles, substitutions and " +
                 "stoppages remaining). In the lineup a slot taken by a substitute shows the player on the pitch now with " +
                 "his position and role in possession, read from his own match player row (no out-of-possession entry: " +
                 "the game gives no source for it; a warning says so; if that row can't be read the role is missing too), and the " +
                 "slot of a player sent off and not replaced is left out (fewer than eleven). A slot with no position or role " +
                 "and no substitute (uncertain: true, plus a warning) means the tactic and the players list disagree mid-substitution: " +
                 "the player named may be leaving, so ask again in a few seconds. get_tactics only has the one saved before the match, so use 'tactic' for a " +
                 "match in progress (left out when the game doesn't answer it, with a warning, and from a light poll " +
                 "with includePlayers false). With no match in progress it answers normally with inMatch false and a message " +
                 "(not an error); it does the same when the game has a match but its match screen isn't open. " +
                 "To follow a match, call it no more than once every 10-15 seconds of real time (10 is the floor): " +
                 "the game simulates fast, so the minute can move more than a minute per second at high speed. " +
                 "Each call reads the game several times: normally six small reads (the game's flag, the match, " +
                 "the 46 match players, each side's players' numbers, and the match players again for the substitutes' roles). If the game won't answer a list in one " +
                 "go, the items are read one by one (around a hundred small reads, within a 20 s deadline), which " +
                 "is slow, and the answer's warnings say so; if the deadline runs out, the usual result is an error (the answer can't be trusted, ask again), not a partial answer. A full answer is about 10-15 KB (46 players). " +
                 "includePlayers=false skips the match players list and the players in the answer (score, clock, " +
                 "context, and team numbers and cards from the numbers lists): fewer reads and a much smaller " +
                 "answer, but not free. Read-only: it never changes " +
                 "the match. Returns an error when the game isn't running, is busy processing, or no save is loaded.")]
    public static async Task<string> GetLiveMatch(
        IHttpClientFactory httpFactory,
        [Description("False leaves out both sides' players (score, clock, context and team numbers only), " +
                     "for a lighter poll (it skips reading the match players; the numbers lists are still read).")]
        bool includePlayers = true,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var response = await http.GetAsync(
            $"/api/v1/match/live?includePlayers={includePlayers.ToString().ToLowerInvariant()}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
