using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class FitnessTools
{
    [McpServerTool(Name = "get_fitness", Title = "Squad fitness (Medical Centre)", ReadOnly = true, OpenWorld = false)]
    [Description("Get the user's first team as the Medical Centre sees it, read live from the game, changing nothing, " +
                 "highest injury risk first (sorted by the risk number, not by text). For each player: condition and match " +
                 "sharpness (percent, plus the game's word for it), the game's fatigue number (higher is more tired; it runs " +
                 "below zero, so compare players rather than read it alone), recent match load (the game's text on matches and " +
                 "minutes in the last days), the overall injury risk number (higher is riskier) with its main reason and the " +
                 "Medical Centre's note, and any current injury: what, how and where it happened, returnDays to the expected " +
                 "return (the number to compare) with the game's text, whether it is recurring and the advice on minutes for the " +
                 "next match. Labels, reasons and notes are the game's text in the game's language: show them, never match on them. " +
                 "Use it to plan rotation and decide who needs a rest. Returns an error when the game isn't running or no save is loaded.")]
    public static async Task<string> GetFitness(IHttpClientFactory httpFactory, CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var response = await http.GetAsync("/api/v1/fitness", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
