using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class SquadDepthTools
{
    [McpServerTool(Name = "get_squad_depth", Title = "Squad depth", ReadOnly = true, OpenWorld = false)]
    [Description("Get the squad depth chart for one tactic slot in the running game: for every lineup position and role, " +
                 "the top N squad candidates ranked by role rating (0-20, the game's stars), with their condition, match " +
                 "sharpness, injury, whether they are in the starting eleven and nextMatch (the availability get_squad " +
                 "gives: available, reasons such as Injured or Suspended, warnings). For the active slot (the default), " +
                 "both phases, each position and role by its key. For an inactive slot, the in-possession phase only, " +
                 "without switching tactics in the game: its positions are the ones the game's labels spell out (a " +
                 "position that can't be told has none), and a role is found from the abbreviation in the game's label " +
                 "only when exactly one role of that position has it; a slot whose role is not found has roleKnown " +
                 "false and no candidates (that says nothing about who can play there), and the note says so. Replaces " +
                 "calling get_role_fit repeatedly per position. A few reads of the game, one per position and phase. " +
                 "Fails with a 503 when the game isn't running or no save is loaded.")]
    public static async Task<string> GetSquadDepth(
        IHttpClientFactory httpFactory,
        [Description("Tactic slot number (1 to 3). Omit to inspect the active tactic slot.")]
        int? slot = null,
        [Description("How many candidates to list per position and role, best first (1-40). Defaults to 3.")]
        int top = 3,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var query = slot is { } slotNumber ? $"slot={slotNumber}&top={top}" : $"top={top}";

        var response = await http.GetAsync($"/api/v1/tactics/squad-depth?{query}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
