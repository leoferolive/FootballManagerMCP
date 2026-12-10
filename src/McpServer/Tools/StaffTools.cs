using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class StaffTools
{
    [McpServerTool(Name = "get_staff", Title = "Club staff", ReadOnly = true, OpenWorld = false)]
    [Description("List the user's club's staff (backroom, youth coaches and board) from their running Football Manager 27 save, read live " +
                 "from the game, changing nothing: for each person the game's id, name, job (the game's own wording, in the " +
                 "game's language), contract end (yyyy-MM-dd; left out for people without a contract, such as the board) " +
                 "and the staff attributes the game shows (1-20: coaching attacking/defending/fitness/tactical/technical/" +
                 "goalkeepingCoaching/workingWithYoungsters, mental determination/motivating/adaptability/tacticalKnowledge/" +
                 "negotiating, physiotherapy, sportsScience, and judgingPlayerAbility/judgingPlayerPotential/judgingStaffAbility " +
                 "for scouting). An attribute the game shows as '-' (not applicable to that job) is left out, never a zero; board " +
                 "members have no attributes. The answer holds the whole staff (about 40 people at a club with youth teams, " +
                 "roughly 20 KB) in the game's order, with count. Use it to answer who the coaches, scouts and physios are, " +
                 "how good they are and whose contracts end soon. The job text is in the game's language and is not a stable key. " +
                 "Who handles training, tactics, set pieces, scouting, contracts and media is NOT read yet (responsibilities.available " +
                 "is false; the game's properties for it were never seen answering, probably only while its responsibilities screen " +
                 "is open, not confirmed): never infer it from the jobs listed. " +
                 "Changing responsibilities is not supported yet. Returns an error when the game isn't running or no save is loaded.")]
    public static async Task<string> GetStaff(IHttpClientFactory httpFactory, CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var response = await http.GetAsync("/api/v1/club/staff", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
