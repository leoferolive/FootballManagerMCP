using System.ComponentModel;
using System.Net.Http.Json;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class TacticsTools
{
    [McpServerTool(Name = "get_tactics", Title = "Tactics", ReadOnly = true, OpenWorld = false)]
    [Description("Get the user's tactics from their running Football Manager 27 save, read live from the game without " +
                 "changing anything. Returns the three tactic slots (numbered 1-3 as in the game: name, which one is " +
                 "active, and the game's own 'tactical effectiveness' assessment of each: overall, player ability with " +
                 "role suitability and capability, player buy-in, tactical understanding by area and complexity, " +
                 "next-match outlook, the assistant's advice and any warnings), each slot's eleven positions with role " +
                 "abbreviations and the player the game would put there; and the active tactic in full: formations in " +
                 "and out of possession, mentality, style, team instructions, and per lineup slot the player, their " +
                 "position and role in each phase, their rating in that role, and their rating in every other role " +
                 "available at that position. Effectiveness scores are 0-100; role ratings are 0-20 (the game's stars, " +
                 "20 = five stars). Inactive slots are rated with the current eleven moved into that tactic by slot " +
                 "index, which is what switching would do, so a player can look misplaced there. Positions use FM's " +
                 "English codes with L/R for the side of a central line (DCL, MCR) in 'position', beside the game's " +
                 "own label (position and role abbreviations in its display language) in 'inPossession'. In the active " +
                 "tactic's slot 'position' is exact; in the other slots it is read off the label (positionInferred is " +
                 "true: check it against the formation's name) and is null when it " +
                 "can't be told (e.g. a wing-back the active tactic gives no clue to), so then go by the label. " +
                 "Settings, roles and recommendedStyles come with keys (the game's English identifiers, as set_tactic " +
                 "takes them) beside the game's labels, which are in its display language. A team instruction is null when " +
                 "the tactic holds no option for it; that can't be written back with set_tactic. Until the game's tactics " +
                 "screen has been opened, team instructions come as the game's property names (and only the main ones), " +
                 "which set_tactic may not accept. Returns an error when the game " +
                 "isn't running or no save is loaded. The whole answer is about 23 KB and takes a couple of seconds: slot " +
                 "and includeRoleOptions narrow it, the second by about 14 KB. Each lineup slot of the active tactic also carries, in " +
                 "'inPossession' and 'outOfPossession', 'instructions': the player instruction groups of that phase that have an option " +
                 "set (by the user or the role) or are locked, each with groupKey/groupLabel, optionKey/optionLabel (keys are the ones " +
                 "set_tactic and get_tactic_options use; absent = not set) and locked (true when the role or position fixes the group, " +
                 "so it changes only with the role). A group not listed is not set; an empty list means none is. 'instructions' is " +
                 "absent for a slot whose read failed (a warning says so). They cost 22 more reads of the game (a few at a time, " +
                 "about a second); includePlayerInstructions=false skips them. includeSetPieces adds 'setPieces' (see that parameter), six small reads made together, about 0.3 s and ~20 KB transferred from the game (the answer itself adds only a few KB). " +
                 "Set pieces are written with set_set_pieces. The active tactic also carries the matchday squad's bench: 'bench' lists the " +
                 "substitutes in the order of the bench's places (index 11 on, playerId and playerName, the ids set_tactic's bench takes in " +
                 "that order, so a read can be written back); an empty place has only its index; a place held by a player outside the " +
                 "first-team squad (a youth player, say) has its index and a 'note' but no id, so set_tactic's bench can't name him: " +
                 "a bench given up to or past that place puts another player there, one that stops before it keeps him. An empty list means no substitute is " +
                 "selected (with a warning), and 'bench' left out means the game didn't answer (a warning says so). 'noLineupSelected' is true when " +
                 "the game holds no player for any of the eleven slots (no selection for the match; their names are empty because " +
                 "of that, with a warning): pick them with set_tactic lineup. The bench costs two more reads of the game (one when no " +
                 "place is filled); there is no need for set_tactic's dry run to see who is on it.")]
    public static async Task<string> GetTactics(
        IHttpClientFactory httpFactory,
        [Description("Only this tactic slot (1-3): it alone is evaluated and listed (about 3 KB, and the game rates only " +
                     "this one), and the active tactic comes in full only when it is this slot. Leave out for all three " +
                     "slots and the active tactic.")]
        int? slot = null,
        [Description("False leaves out, for each lineup position, its rating in every other role of that position " +
                     "(roleOptions comes back empty; about 800 bytes per player, 14 KB for the eleven). The position's " +
                     "own role and rating stay. To compare roles use get_role_fit.")]
        bool includeRoleOptions = true,
        [Description("True adds 'setPieces': captain and vice-captain (id and name); 'responsibility' (takers, personnel and tactic, " +
                     "each with managerControls and the person responsible); 'penaltyTakers' in the game's order, first is the main " +
                     "taker; and 'takers' for corners, freeKickDirect (within shooting range), freeKickWide, freeKickLong and throwIns " +
                     "(one list for all three thirds: the game keeps one), each with leftFoot and rightFoot lists (the left-footed and the right-footed takers, not pitch sides) in the game's order. " +
                     "A person has gameIndex always, and id and name when they are in the first-team squad or the user's manager; " +
                     "others (youth, reserves) come with gameIndex only and a warning. Six small reads together (about 0.3 s, ~20 KB " +
                     "transferred from the game, a few KB in the answer); an empty taker list may mean none is set or that the game decides (unknown); a part the game doesn't send is a warning and the rest still comes. Seen on 27.2.0 with the " +
                     "Set Pieces screen closed but opened once in the session; a cold session is not tested. Taker lists are by foot: the game keeps a " +
                     "list of left-footed and one of right-footed takers (read with the game's pitch side 0 and 1). False (the default) leaves it out.")]
        bool includeSetPieces = false,
        [Description("With includeSetPieces: also 'setPieces.routines', the attacking routines of corners, the three free-kick kinds and " +
                     "the three throw-in thirds, each routine spot by spot (category type, slot, the player the game would put there now, " +
                     "its instruction and the options the spot offers), which set_set_pieces targets. About twenty reads of the game " +
                     "(a few seconds, ~100 KB transferred). False (the default) leaves it out.")]
        bool includeSetPieceRoutines = false,
        [Description("False leaves out each lineup slot's 'instructions' (the player instructions in and out of possession, " +
                     "with 'locked'), saving 22 reads of the game. True (the default) includes them for the active tactic.")]
        bool includePlayerInstructions = true,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var query = new List<string>();

        if (slot is not null)
        {
            query.Add($"slot={slot}");
        }

        if (!includeRoleOptions)
        {
            query.Add("includeRoleOptions=false");
        }

        if (includeSetPieces)
        {
            query.Add("includeSetPieces=true");
        }

        if (includeSetPieceRoutines)
        {
            query.Add("includeSetPieceRoutines=true");
        }

        if (!includePlayerInstructions)
        {
            query.Add("includePlayerInstructions=false");
        }

        var response = await http.GetAsync(query.Count == 0 ? "/api/v1/tactics" : $"/api/v1/tactics?{string.Join('&', query)}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }

    [McpServerTool(Name = "get_role_fit", Title = "Role fit", ReadOnly = true, OpenWorld = false)]
    [Description("For one position, list every role the game offers there (in or out of possession) with its key, " +
                 "the attributes each role relies on most, and the squad players the game rates best in it (0-20, the " +
                 "game's stars, 20 = five stars). Players who can't play the position at all are left out. Use it to " +
                 "find who should fill a slot, which role suits a player better, or where the squad is thin. Role and " +
                 "attribute names are in the game's display language; keys are what set_tactic takes.")]
    public static async Task<string> GetRoleFit(
        IHttpClientFactory httpFactory,
        [Description("FM's position code: GK, SW, DR, DL, DC, WBR, WBL, DM, MR, ML, MC, AMR, AML, AMC or ST. For a " +
                     "central slot like DCL or MCR, use the code without the side (DC, MC).")]
        string position,
        [Description("True for the in-possession roles, false for the out-of-possession ones.")]
        bool inPossession = true,
        [Description("How many players to list per role, best first (1-40).")]
        int top = 5,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var query = $"position={Uri.EscapeDataString(position)}" +
                    $"&inPossession={inPossession.ToString().ToLowerInvariant()}" +
                    $"&top={top}";

        var response = await http.GetAsync($"/api/v1/tactics/role-fit?{query}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }

    [McpServerTool(Name = "get_tactic_options", Title = "Tactic options", ReadOnly = true, OpenWorld = false)]
    [Description("List everything a tactic can be set to in the running game, read live without changing anything: " +
                 "tactical styles, mentalities, the formations the game offers for each phase, every team instruction " +
                 "with its options and the active tactic's current choice, the player instruction groups of each " +
                 "phase with their options, and every role key. Each comes as a key (the game's English identifier, " +
                 "whatever language the game runs in), which is what set_tactic takes, and the game's label. Formation " +
                 "keys are the game's internal names and don't always match the shape it shows (343DMWide is labelled " +
                 "5-2-3): go by the label. Which roles a position offers, and who suits them, comes from " +
                 "get_role_fit. Returns an error when the game isn't running, or until the tactics screen has been " +
                 "opened once in the game session.")]
    public static async Task<string> GetTacticOptions(IHttpClientFactory httpFactory, CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var response = await http.GetAsync("/api/v1/tactics/options", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }

    [McpServerTool(Name = "set_tactic", Title = "Set tactic", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Create or change a tactic in one of the user's three tactic slots in the running game, by key (see " +
                 "get_tactic_options, get_role_fit, get_tactics and get_squad). Anything left out stays as it is. " +
                 "By default this is a dry run: it checks every key and returns the planned steps without changing " +
                 "anything. Show the user the plan, and only call again with apply=true once they have agreed. " +
                 "The game applies changes in its own order: switching to the slot, style, mentality, team " +
                 "instructions, formations, then the lineup (picks, position moves, roles, player instructions), then the " +
                 "bench (substitutes); the " +
                 "first failed step stops the rest, and the answer reports each step as Done, Failed or Skipped, and " +
                 "each setting asked for that the tactic already holds as Unchanged (a role can set a player " +
                 "instruction itself: playmakers take more risks). " +
                 "Effects to tell the user about: writing a slot makes it the tactic the team plays, and it stays " +
                 "active afterwards; a new style resets the mentality and every team instruction to that style's own " +
                 "(the ones given here are set after it); a formation change makes the game put players in other slots " +
                 "and reset roles, so give the lineup in the same call; the starting eleven is the team's selection, " +
                 "shared by all slots, so bringing players in changes it whichever tactic is played. A dry run can't " +
                 "see a slot's settings until it's active, nor positions after a formation change: those steps are " +
                 "planned at apply time. Refused while a match is being played. " +
                 WriteReports.ResultNote + PlanTokenQuery.ApplyNote)]
    public static async Task<string> SetTactic(
        IHttpClientFactory httpFactory,
        [Description("The slot to write, 1 to 3. Use slot 2 unless the user asked for another; if slot 2 holds no " +
                     "tactic or the user keeps one of their own there, ask the user which slot to use.")]
        int slot,
        [Description("Tactical style key, e.g. BlankSlate or Gegenpress. Changing it resets the mentality and team " +
                     "instructions to the style's own, before the ones given here are set.")]
        string? style = null,
        [Description("Mentality key: VeryDefensive, Defensive, Cautious, Balanced, Positive, Attacking or VeryAttacking.")]
        string? mentality = null,
        [Description("Team instruction key to option key, e.g. {\"Tempo\": \"HigherTempo\", \"LineOfEngagement\": " +
                     "\"LineOfEngagementHigh\"}. Instructions not given keep their option. Give an option key, never null: " +
                     "an instruction get_tactics shows as null has no option set, and none can be written for it.")]
        Dictionary<string, string>? teamInstructions = null,
        [Description("Formation keys for each phase, e.g. 433DMWide in possession and 4141DM out of it.")]
        PhaseValues? formation = null,
        [Description("Players of the starting eleven to place. To change who plays, list all eleven, each with a " +
                     "position for both phases; otherwise list only the players to change. Exactly one goalkeeper, and " +
                     "the goalkeeper's slot stays GK.")]
        List<LineupEntry>? lineup = null,
        [Description("The substitutes by FM id, in the bench's order from its first place (the bench has as many " +
                     "places as the competition allows; the answer says how many if too many are given). Players not " +
                     "in the starting eleven, nor trialists, who can't be picked. Places after the last one given keep " +
                     "whoever holds them. Left out, the bench stays as it is, and the answer warns when it's empty: " +
                     "always set it when setting up a match.")]
        List<int>? bench = null,
        [Description("False (the default) only checks and plans. True writes to the game: only once the user has " +
                     "agreed to the plan.")]
        bool apply = false,
        [Description(PlanTokenQuery.ArgumentDescription)]
        string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var response = await http.PostAsJsonAsync(
            $"/api/v1/tactics?{PlanTokenQuery.Of(apply, planToken)}",
            new { slot, style, mentality, teamInstructions, formation, lineup, bench }, cancellationToken);

        return await response.ReadWriteReportOrError("get_tactics", cancellationToken);
    }

    [McpServerTool(Name = "set_set_pieces", Title = "Set set pieces", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Change the active tactic's set pieces in the running game, through the Set Pieces screen's own events: the " +
                 "ordered taker lists (takers), asking the set-piece coach or assistant to fill them (assistant), the penalty " +
                 "order (penaltyOrder), and the routines (instructions of a spot, moves of a spot). Read what is there first " +
                 "with get_tactics includeSetPieces=true (and includeSetPieceRoutines=true for the routines): it gives the kinds, " +
                 "the routines' index, each category's type and each spot's slot and options that this takes. Anything left out " +
                 "stays as it is. ADDING takers (a list naming a player not in it yet) needs plugin 0.15.0 or newer and is refused, with nothing " +
                 "changed, on an older one; the right-footed add has never been recorded from the game's own screen and is untested. Taker lists are by FOOT, not by pitch side: the game keeps a left-footed list and a right-footed " +
                 "list per kind, and takers sets one whole list (kind corners|freeKickDirect|freeKickWide|freeKickLong|throwIns, " +
                 "foot left|right, players by FM id with the main taker first): the tool plans the removals, the one add (new takers " +
                 "go to the end) and the moves, and the game takes only players who suit the foot, so a player it refuses shows as " +
                 "a Failed step. Penalties: penaltyOrder moves the named players to the front, in that order (they must be in the " +
                 "game's penalty list). A routine spot's instruction is set by its label among its options (the game's " +
                 "language); the game fills the spots with the squad's best available player of the category at match time, so " +
                 "players change spots through instructions and moves, not by name. A move drags a spot onto another: it goes to " +
                 "the other's category and the game picks its rank (the answer's notes say to read it back); one move per routine " +
                 "per call. Attacking routines only. Refused, changing nothing, when the manager has delegated the takers (takers, " +
                 "assistant, penalties) or the set-piece tactic or personnel (routines): the user must take it back in the game. " +
                 "A dry run (the default) plans the steps without changing anything: show the user and ask. Applying sends each " +
                 "step and reads the game back, reporting each as Done, Failed (the game refused or shows something else), " +
                 "Unknown or Skipped; the first failure stops the rest. Taker lists and penalties aren't tied to a tactic slot. " +
                 "Refused while a match is being played. " +
                 WriteReports.ResultNote + PlanTokenQuery.ApplyNote)]
    public static async Task<string> SetSetPieces(
        IHttpClientFactory httpFactory,
        [Description("Whole ordered taker lists: [{\"kind\": \"corners\", \"foot\": \"left\", \"players\": [FM ids, main taker first]}]. Players not named leave the list.")]
        List<TakerListArgument>? takers = null,
        [Description("Ask the assistant to fill lists: [{\"kind\": \"corners\", \"feet\": \"left|right|both\"}]. Not together with takers for the same kind.")]
        List<AssistantArgument>? assistant = null,
        [Description("FM ids in the order penalties are taken; naming the first few is enough, the rest keep their order.")]
        List<int>? penaltyOrder = null,
        [Description("Routine spots' instructions: [{\"kind\": \"corners\", \"routine\": 0, \"category\": 4, \"slot\": 1, \"instruction\": \"label from the spot's options\"}]. Kinds: corners, freeKickDirect, freeKickWide, freeKickLong, throwInDefensive, throwInMiddle, throwInAttacking.")]
        List<InstructionArgument>? instructions = null,
        [Description("Routine spots dragged onto another's place: [{\"kind\": \"corners\", \"routine\": 0, \"fromCategory\": 7, \"fromSlot\": 1, \"toCategory\": 5, \"toSlot\": 0}].")]
        List<SpotMoveArgument>? moves = null,
        [Description("False (the default) only checks and plans. True writes to the game: only once the user has agreed to the plan.")]
        bool apply = false,
        [Description(PlanTokenQuery.ArgumentDescription)]
        string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var response = await http.PostAsJsonAsync(
            $"/api/v1/tactics/set-pieces?{PlanTokenQuery.Of(apply, planToken)}",
            new { takers, assistant, penaltyOrder, instructions, moves }, cancellationToken);

        return await response.ReadWriteReportOrError("get_tactics", cancellationToken);
    }
}
