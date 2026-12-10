using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class TransfersTools
{
    [McpServerTool(Name = "get_transfer_status", Title = "Transfer status", ReadOnly = true, OpenWorld = false)]
    [Description("Get the user's club's transfer negotiations and the squad's transfer situation from their running Football Manager 27 save, " +
                 "read live from the game, changing nothing. It follows the negotiations that answer days later: it answers 'did anyone " +
                 "make an offer for my player?', 'what did the club I offered to say?', 'who is on the transfer list?' and 'whose contract " +
                 "ends soon?'. Sections: incomingOffers (formal proposals other clubs have on the user's players: playerId, playerName, " +
                 "club {id, name}, type in the game's words, fee, and date when the game gives one; an offer of type 'end of contract' is " +
                 "a club approaching a player whose contract is ending, dated when it ends, with fee 0; when the club's transfer activity " +
                 "screen has the offer too it also carries offerId, status/statusId, requiresResponse, canAccept, canStall, " +
                 "canRejectCancelWithdraw and terms; canAccept was only seen false, on offers already accepted, so its value on an offer " +
                 "awaiting an answer is unverified), interests (clubs that only show " +
                 "interest in a player, no offer yet, with the game's word for it, e.g. 'active interest'), listed (players listed for " +
                 "transfer and/or loan: listedForTransfer, listedForLoan, with the game's status text and hint), expiringContracts " +
                 "(contracts ending within expiringWithinMonths, soonest first: endDate, monthsLeft, canBeOfferedContract = whether a " +
                 "renewal can be offered now, activeTransferOffersCount, and what a renewal starts from: wage, squadStatus = the squad " +
                 "role agreed, renewalAdvice = the staff's advice, bonuses and clauses [{name, value, info}] as the contract screen lists " +
                 "them, release clauses among the clauses; about 0.3-1 KB per expiring contract) and outgoingOffers (the offers the user made: club, type and " +
                 "typeId, status in the game's words and statusId (the negotiation stage, e.g. 'Contract' = talks with the player), fee, " +
                 "wage offered as text, requiresResponse, canRejectCancelWithdraw, canAccept, canStall, offerId, terms; omitted when the activity screen couldn't be read, and " +
                 "then a warning says so; an empty list means none). Every fee is { amount, display }: display is the game's own text in " +
                 "the user's currency (quote it); amount is the game's raw number when it sends one (the squad's offer list sends text " +
                 "only, so amount is absent there) and is in pounds sterling (checked live against offers: 15282 raw = \"95m R$\", where m is mil, thousand: 95,000 R$; " +
                 "a loan's amount is its fee per week while display is per month): never show it as money in the user's currency. " +
                 "terms is the activity screen's table in the game's words: feeNote (for a loan, the share of the wage paid), clauses " +
                 "(for a loan, its duration and the squad role promised), options, duration, summary, moreClauses (clauses the table " +
                 "hides); the offer's deadline and full fee breakdown (instalments, add-ons, sell-on) aren't readable here. Text (types, statuses, interest kinds, hints) is in the game's display language. " +
                 "typeId, statusId and the status categories are the game's numbers; only the ones in the field docs were seen live, the " +
                 "others are unverified, so rely on the text. Offers an AI club makes to a squad player come from his offer list; offers the " +
                 "user made and offers on the transfer activity screen are told apart by which club buys. This tool only reads: to act on a " +
                 "negotiation use the game. Returns an error when the game isn't running or no save is loaded; the game must be idle " +
                 "(not processing).")]
    public static async Task<string> GetTransferStatus(
        IHttpClientFactory httpFactory,
        [Description("List the contracts that end in this many months or fewer (0-120), 6 by default.")]
        int expiringWithinMonths = 6,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var response = await http.GetAsync($"/api/v1/transfers/status?expiringWithinMonths={expiringWithinMonths}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
