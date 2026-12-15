using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class SquadTools
{
    [McpServerTool(Name = "get_squad", Title = "Squad", ReadOnly = true, OpenWorld = false)]
    [Description("Get a squad of the user's club from their running Football Manager 27 save, read live from the game: the first team by default, " +
                 "or the reserves, B team or a youth team (Sub-23/21/20/19/18/17 ...) with the squad parameter (get_club_teams lists them). " +
                 "For each player: FM id, name, age, positions (the game's label) with positionCodes (every position as FM's " +
                 "English codes: GK, DL, WBL, DM, AMC, ST, ...), his preferred foot (foot: LeftOnly, Left, RightOnly, Right or " +
                 "Either, with the game's label and how well he uses each foot, 1-20), best role, personality, morale, condition (%, absent " +
                 "while injured), match sharpness (%), injury status, average rating this season, and the statuses the " +
                 "game shows for them (its status icons), each with the game's English key, label and details: " +
                 "injuries and fitness tests, TransferListed, PlayerWaitingOnPromiseForHappiness (with the promise), " +
                 "Wanted (the clubs watching them), AvailableForReserveTeam, reactions to press conferences and team " +
                 "talks, needing a rest, language courses, and so on. Players on trial at the club are in the squad " +
                 "too, with trialUntil, the day their trial ends (end_trials lets them go). Optionally the club's players on loan elsewhere (includeLoanedOut, in a separate loanedOut list), and each " +
                 "player's contract (includeContracts: end date, wage, value, asking price, transfer status, offers " +
                 "received) and visible attributes (1-20), grouped as technical, mental, physical and goalkeeping; a {min, max} " +
                 "range instead of a number means scouting is incomplete. Text values (positions, roles, morale, personality) are in " +
                 "the game's display language; use positionCodes, not positions, to reason about where a player can play. " +
                 "Each player also has nextMatch {available, reasons, warnings, note}: derived from the statuses already read (no extra read). " +
                 "available false = a reason keeps him out (Injured, Suspended, NotRegistered, Ineligible, InternationalDuty, OnLoan; each with key, label, detail); " +
                 "null = a status key we can't classify (see note), so do not assume he is available; true = nothing blocks him. warnings never block: " +
                 "FitnessTest, NeedsRest, OnAYellowCard (one more yellow means suspension), Tired, Jaded, LacksMatchFitness, LowMatchSharpness (below 60%, an assumed threshold), ... " +
                 "A player in rehab (InjuredInLightTraining while isInjured) counts as Injured. Suspended and Ineligible come from the game's status row " +
                 "with an IneligibilityReason (shown in statuses with the game's own name for the reason, from FM.UI.PlayerIneligibilityReasonFlag, or Suspended/Ineligible when the game doesn't send that enum); reason 10 (cannot be registered for the next match) is NotRegistered. InternationalDuty is not yet confirmed live. " +
                 "isOnLoanIn (only when true) marks a player the club has on loan in. Optional: includeRegistration (squad registration per competition and each player's Registered/Unregistered/Exempt status, which also feeds nextMatch) and includeDiscipline (suspensions with banLength and countRemaining raw (not yet confirmed live which is the matches left), cards per scope, a warning one card from a ban). " +
                 "Another squad (squad set) has the same fields and options, except includeRegistration, includeDiscipline and includeLoanedOut (first team only); " +
                 "each player has alsoInSquads (the other squads of the club he is also in, e.g. a youth player who trains with the first team), and the answer has teamId and squadKey. " +
                 "A warning says the season numbers of a player in another squad may count his matches for the whole club, not only that squad's (and, for a player on loan in, for other clubs too), and that statuses and nextMatch are read with that team as the context (which next match nextMatch refers to is not verified live). A squad with no players is a valid answer (empty players, with a warning). " +
                 "Returns an error when the game isn't running or no save is loaded, or when the club has no squad as asked (the error lists the squads it has).")]
    public static async Task<string> GetSquad(
        IHttpClientFactory httpFactory,
        [Description("Include every player's visible attributes. A much larger answer (about 0.9 KB more per player: " +
                     "around 33 KB more for a squad of 38), so only ask for it when attributes matter, e.g. picking a " +
                     "lineup or judging a player; playerIds and positions cut it to the players that matter.")]
        bool includeAttributes = false,
        [Description("Include hidden data: personality attributes (professionalism, ambition, loyalty, pressure, " +
                     "temperament, ...) and current/potential ability. FM keeps these hidden on purpose and seeing them " +
                     "changes how the game is played, so you MUST ask the user and get their explicit agreement before " +
                     "setting this to true. Without FM's In-Game Editor the game masks them: they come back null and " +
                     "hiddenDataMasked is true.")]
        bool includeHidden = false,
        [Description("Include each player's numbers this season, all competitive matches together: appearances, " +
                     "minutes, goals, assists, xG, non-penalty xG, xG overperformance (goals minus xG; below zero means " +
                     "finishing below the chances' worth), xG per shot (chance quality), xA, shots per 90, shots on " +
                     "target, key passes, chances created and pass completion. For a fuller line per player, including " +
                     "defensive, pressing and goalkeeper numbers per 90, use statGroups.")]
        bool includeStats = false,
        [Description("Per-90 stat groups to add for every player, any of: shooting, creating, passing, defending, " +
                     "pressing, aerial, physical, goalkeeping, discipline (several allowed). " +
                     "shooting (goals, xG, non-penalty xG, shots, shots on target and shots from outside the box per 90, plus " +
                     "npxG+xA per 90), creating (assists, xA, key passes, chances created, dribbles, crosses attempted and " +
                     "completed per 90, cross completion %, fouls won, open-play crosses attempted and completed in total and per 90), passing " +
                     "(progressive passes, passes attempted and completed in total and per 90, pass completion % from the totals), defending " +
                     "(tackles completed and attempted per 90, tackle %, key tackles, interceptions, blocks, shots blocked, clearances, " +
                     "possession won and lost, fouls made, goal mistakes), pressing (pressures attempted and completed per " +
                     "90 and the success %), aerial (header attempts and headers won per 90, header %, key headers), physical " +
                     "(km run and sprints per 90) and goalkeeping (saves and saves per 90, held, parried and tipped, save % and " +
                     "the save % the shots faced were worth, xG prevented in total and per 90, clean sheets, goals conceded " +
                     "per 90, penalties faced and saved; only for players who faced shots) and discipline (yellow and red cards, " +
                     "offsides, in total and per 90, all competitions of the season). shooting also has shots on target %, " +
                     "penalties taken and scored, goals from outside the box and from direct free kicks, and free-kick shots (totals). " +
                     "Each player gets a statGroups block: 'usage' first (appearances, startingAppearances, subAppearances, playerOfTheMatchAwards, averageRating, heightCm, minutes, detailed: whether the game tracked " +
                     "his running and possession, and distanceKmPer90: an outfield player under about 9 has only partial " +
                     "tracking), then each group. Season numbers, all competitive matches for the club together; rates are " +
                     "exact (total / minutes x 90) and percentages run 0-100. A zero is a real zero. A group that's missing " +
                     "means the game didn't track it for that player (detailed false drops pressing, passing, physical and " +
                     "defending) or wasn't asked for. Under 90 minutes only 'usage' comes, and below ~900 minutes a rate " +
                     "still misleads. Adds about 0.15 KB per player per group (all nine: about 45 KB for a squad of " +
                     "40-46), so ask only for the groups the question needs. Leave empty for none.")]
        List<StatGroup>? statGroups = null,
        [Description("Only these players, by FM id (the ids get_squad gives). Ids that aren't in the squad are left out " +
                     "with a warning in the answer, not an error. Cuts the answer to the players asked for: a squad " +
                     "player is about 0.35 KB, 1.2 KB with attributes, 1.5 KB with stats too.")]
        List<int>? playerIds = null,
        [Description("Only players who can play one of these positions (several allowed), by FM's English codes: GK, SW, " +
                     "DR, DL, DC, WBR, WBL, DM, MR, ML, MC, AMR, AML, AMC, ST. A player counts if any of his positionCodes " +
                     "is listed. Combined with playerIds, both must hold.")]
        List<string>? positions = null,
        [Description("Include each player's contract and transfer situation, as a 'contract' block: its kind and term, " +
                     "end date (absent when it has none), wage {amount, display}, value (the game's estimate, as text), " +
                     "askingPrice {amount}, transfer status, canBeOfferedContract (a renewal can be offered) and " +
                     "activeTransferOffersCount (offers other clubs have on him). Money: display is the game's text in " +
                     "the user's currency (quote this); amount is the game's raw number, in pounds sterling " +
                     "(wages per week; verified live), NOT the user's currency: never present it as such, and " +
                     "wage is what the user's club pays (only its share for a loaned-in player; absent, not zero, when the game says N/D) and fullWage " +
                     "is the whole contract's wage ({amount, display}, same unit), so a loanee's fullWage is normally above his wage; " +
                     "askingPrice has no display and its unit is inferred (pounds sterling), so say so. Use it for 'who's out of " +
                     "contract soon?', 'what does he earn?', 'who's listed?' or 'did anyone get an offer?' (the offers' " +
                     "details aren't readable yet). A value the game hadn't sent is left out, and the answer's warnings " +
                     "name the players it happened to: a missing value is then unknown, not zero. The contract also has startDate, " +
                     "bonuses (appearance, goal, clean sheet, loyalty, ...) and clauses (release clauses of each kind, wage rises, " +
                     "sell-on, ...), each as the game's text {name, value, info, disabled}, and each player gets squadStatus " +
                     "{agreed, future, actual, comparedWithAgreed}: the playing time his contract agrees (now and, when set, for a later " +
                     "season), the one he's getting, and the game's verdict on the two (the game's text; a part it doesn't set is left out). " +
                     "For the players in loanedOut it adds a 'loan' block: startDate, wage {amount, display} during the loan, " +
                     "wageContribution (what the club he's at pays, as text), monthlyFee and unusedMonthlyFee (the game's text only), " +
                     "terms (recall, cups, ...) and options (an option to buy, ...). Payload: about 0.3 KB per player for the basics, " +
                     "plus roughly 0.5-1.5 KB per player with bonuses and clauses (a squad of 38 can add 20-40 KB), so narrow it with " +
                     "playerIds when only some players matter.")]
        bool includeContracts = false,
        [Description("Include the club's players who are on loan at other clubs, as a separate 'loanedOut' list (the game's squad " +
                     "list leaves them out, so they are not in 'players' and playerIds for them only works with this on). Each " +
                     "has the same fields as a squad player plus loanClub (the club he is on loan at) and loanEndDate (the day the loan ends), " +
                     "and gets the contract, attributes, ability and stats the other options ask for " +
                     "(contract end/wage/value are his contract with the user's club). Use it to evaluate a loaned-out player, " +
                     "e.g. when an offer for him arrives. playerIds and positions narrow it too. About 0.35 KB per loaned player, " +
                     "plus the same extras as a squad player. Reads one more list from the game.")]
        bool includeLoanedOut = false,
        [Description("Include the squad's registration per competition ('registrations': window open, deadline, maximum squad size, " +
                     "registered and unregistered counts, whether the squad meets the rules) and each player's registration " +
                     "status in each ('registrations' on the player: Registered, Unregistered or Exempt, e.g. under-21s; " +
                     "decided by the game's lists, not by text). Also makes nextMatch say NotRegistered for a player not " +
                     "registered for the competition of the next match, when the game says which that is (a warning says when it " +
                     "doesn't). A competition whose lists the game left unanswered gives no player status (and a warning names it). Costs three more reads (the squad's ids, the registration competitions and the next match's competition) plus the ineligibility enum; about 0.1 KB per player.")]
        bool includeRegistration = false,
        [Description("Include each player's discipline: 'suspensions' (an active ban with its scope, matches left, duration and " +
                     "reason) and 'discipline' (yellow and red cards per scope, cardsToNextBan, banThreshold, and a warning when " +
                     "one more card means a suspension). A scope is a competition or country as the game writes it. In suspensions, banLength and " +
                     "countRemaining are the game's raw numbers: not yet confirmed live which of them is the matches left. Costs one more read of the squad; " +
                     "about 0.15 KB per player with cards.")]
        bool includeDiscipline = false,
        [Description("Which squad of the club to read: its key (first, youth1, youth2, reserves, team<id>: a key that does not change with the display language; " +
                     "the team's name says the age group), its team id, or its name as the game writes it or a part of it that only one squad has (ignoring case, accents and hyphens: \"sub 20\" finds \"Ituano Sub-20\"), all from get_club_teams. A part several squads share (\"Ituano\") picks the exact whole-name match, else is an error listing the candidates. " +
                     "Default: the first team. Reading another squad doesn't change the game's current team.")]
        string? squad = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var query = $"includeAttributes={includeAttributes.ToString().ToLowerInvariant()}" +
                    $"&includeHidden={includeHidden.ToString().ToLowerInvariant()}" +
                    $"&includeStats={includeStats.ToString().ToLowerInvariant()}";

        if (includeContracts)
        {
            query += "&includeContracts=true";
        }

        if (includeLoanedOut)
        {
            query += "&includeLoanedOut=true";
        }

        if (includeRegistration)
        {
            query += "&includeRegistration=true";
        }

        if (includeDiscipline)
        {
            query += "&includeDiscipline=true";
        }

        if (!string.IsNullOrWhiteSpace(squad))
        {
            query += $"&squad={Uri.EscapeDataString(squad.Trim())}";
        }

        foreach (var group in statGroups ?? [])
        {
            query += $"&statGroups={group.ToString().ToLowerInvariant()}";
        }

        foreach (var id in playerIds ?? [])
        {
            query += $"&playerIds={id}";
        }

        foreach (var position in positions ?? [])
        {
            query += $"&positions={Uri.EscapeDataString(position)}";
        }

        var response = await http.GetAsync($"/api/v1/squad?{query}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }

    [McpServerTool(Name = "get_club_teams", Title = "Club teams", ReadOnly = true, OpenWorld = false)]
    [Description("List the squads of the user's own club in their running Football Manager 27 save: the first team and each reserve, B or youth team " +
                 "(Sub-23/21/20/19/18/17 ... depending on the country) the club has, read live from the game. Each has id (the team's FM id), " +
                 "key (the slot the club keeps it in: first, youth1, youth2, reserves, team<id>; it says where the team is, not the age group), " +
                 "name and league as the game writes them in its display language (league is absent when the game left it unanswered, which a warning says), playerCount and isFirstTeam. " +
                 "Pass a key, id or name as get_squad's squad to read that squad's players. Read only, and the game's current team is not changed. " +
                 "Returns an error when the game isn't running or no save is loaded.")]
    public static async Task<string> GetClubTeams(IHttpClientFactory httpFactory, CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var response = await http.GetAsync("/api/v1/squad/teams", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
