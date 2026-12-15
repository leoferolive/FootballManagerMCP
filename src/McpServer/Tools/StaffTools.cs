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
                 "Who handles training, tactics, set pieces, scouting, contracts and media is read only with includeResponsibilities=true " +
                 "(responsibilities.available then true; otherwise false and a warning): never infer it from the jobs listed. " +
                 "That is the game's responsibilities screen read live (never changed): tabs (id 0-8: board, backroom staff, scouting, " +
                 "transfers and contracts, media, training, tactics, match day, set pieces) > groups (the same group repeats per team: " +
                 "firstTeam true (the game types the club-wide groups -1 and the first team's 0, both reported as firstTeam true), or the youth and reserve teams (here under-20 and under-17) with allTeams=true; recommendedStaffInControl is the game's advice) > items " +
                 "(name; userInControl true when the user's manager handles it; inCharge {id, name, job} of whoever does, the manager " +
                 "included; canChange whether the user may reassign it). Tab, group and item names and jobs are the game's text in the " +
                 "game's language, not stable keys; tab and group ids are stable within a game version. It costs 28 game reads " +
                 "(about 60 responsibilities, about 13 KB) for the first team, 46 (about 25 KB) with allTeams, six at a time: roughly " +
                 "2 to 4 s (estimate: one read took about 0.3 s on one save; it grows when the game is busy); ask for it only when it matters. " +
                 "allTeams alone, without includeResponsibilities, reads nothing and warns. If it can't be read the staff still comes back, with a warning. " +
                 "Changing responsibilities is not supported yet. Each person also has age, nationality, team (the team the job is for, the game's text), " +
                 "department (Coaching, Recruitment or Medical, named by the job's type number through the board's quotas, not by its text; left out " +
                 "for the board; it covers the youth teams' staff too, so it can name more people than the board's count, which is the first team's only: a warning says so), coachingLicence, coachingStyle, bestCoachingCategory, wage {amount, display} (what the club pays; display is the game's text " +
                 "in the user's currency and period, amount the raw number per week), contractStart and contractType, and more attributes " +
                 "(setPieces, peopleManagement, analysingData: read the way upstream's author did, not yet confirmed live here; they are left out when the game doesn't answer them). " +
                 "includeCoaching adds two more reads: 'departments' (count, maxAllowed by the board, vacancies and boardFeedback, the game's text) and " +
                 "'coachingCategories' (AttackingTactical, AttackingTechnical, DefendingTactical, DefendingTechnical, PossessionTactical, " +
                 "PossessionTechnical, Goalkeeping, Fitness, SetPieces), each with the main coach's rating (0-20, the game's stars where 20 = five; a " +
                 "range while knowledge is incomplete), workload (None, Light, Average, Heavy, VeryHeavy: None when no one is loaded in it; how loaded the coaches are) and the coaches assigned " +
                 "with their rating; each coach also gets coachingAssignments. department filters the people to one department (the board, in none, is then left out, with a warning). " +
                 "Payload and read cost: the default answer now asks about 14 more paths per person (age, nation, team, licence, style, best category, " +
                 "wage, contract start and type, job type, three more attributes), roughly 0.15-0.25 KB more per person (a few KB more for about 40 people); " +
                 "department alone, or includeCoaching, adds one read of the board's quotas, and includeCoaching two more (the categories and the coaches' assignments). " +
                 "If a read comes back unanswered, a warning says so: a department or workload left out is unread, never zero or 'the board'. " +
                 "Returns an error when the game isn't running or no save is loaded.")]
    public static async Task<string> GetStaff(
        IHttpClientFactory httpFactory,
        [Description("Also read who handles each responsibility (28 game reads, 13 KB for the first team, a few seconds). Off by default.")]
        bool includeResponsibilities = false,
        [Description("With includeResponsibilities: also the youth and reserve teams' groups (here under-20 and under-17; 46 reads, 25 KB). Default the first team only. Ignored, with a warning, without includeResponsibilities.")]
        bool allTeams = false,
        [Description("Only the people of one department: Coaching, Recruitment or Medical (the department is named by the job's type number, not its text). " +
                     "Leave out for everyone, the board included.")]
        string? department = null,
        [Description("Also read the departments' headcounts against the board's limits and vacancies, and the training coaching categories " +
                     "with the main coach's rating, the workload and the coaches assigned (three more reads in all). Off by default.")]
        bool includeCoaching = false,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var query = $"includeResponsibilities={includeResponsibilities.ToString().ToLowerInvariant()}" +
                    $"&allTeams={allTeams.ToString().ToLowerInvariant()}";

        if (!string.IsNullOrWhiteSpace(department))
        {
            query += $"&department={Uri.EscapeDataString(department)}";
        }

        if (includeCoaching)
        {
            query += "&includeCoaching=true";
        }

        var response = await http.GetAsync($"/api/v1/club/staff?{query}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
