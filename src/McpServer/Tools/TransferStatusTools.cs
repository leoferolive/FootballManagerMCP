using System.ComponentModel;
using System.Net.Http.Json;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class TransferStatusWriteTools
{
    [McpServerTool(Name = "set_transfer_status", Title = "Set transfer status", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("List or unlist players of the user's own squad for transfer and/or loan, through each player's own menu in " +
                 "the running game (\"Set transfer status\"), as the user would one by one. Up to 50 players per call, by FM id " +
                 "(from get_squad). transferStatus: Listed (on the transfer list) or NotSet; loanStatus: Listed (available for " +
                 "loan), NotSet or Unavailable (unavailable for loan); give either or both, and the one left out stays as it is. " +
                 "Listing a player invites offers and the game may add news and morale effects, so confirm with the user. Only " +
                 "those entries are ever sent: the game's offer options (\"accept all offers\" and the like, which sell a player " +
                 "without asking) are never touched, and neither is the asking price, which the game sets itself when a player is " +
                 "listed (read it with get_transfer_status or get_squad includeContracts; to change it use the game). Players who " +
                 "already have the status asked for, or who aren't the club's own, are skipped with the reason; ids the game " +
                 "doesn't hold come back as notFound. By default a dry run that lists, per player, the menu entries it would pick " +
                 "(in the game's language), the game's confirmation text for it and his statuses now; applying sends the entry " +
                 "as the menu does and the game doesn't show that dialog. Show the user the players and the change and ask. If the plan has " +
                 "changed by the apply (the players differ), nothing is sent. After sending, each player's statuses are read back " +
                 "(after, with the game's number, text and hint); one that doesn't show the change is marked unconfirmed. Applying " +
                 "stops at the first player the game refuses, stops answering for, or whose statuses don't read back as asked, and " +
                 "says so, keeping the ones already done. About a second per " +
                 "player. Refused while a match is being played. " +
                 WriteReports.ResultNote + PlanTokenQuery.ApplyNote)]
    public static async Task<string> SetTransferStatus(
        IHttpClientFactory httpFactory,
        [Description("The squad players' FM ids (at most 50). Players of the user's club who are on loan at another club are found by their id too (the club's list of players out on loan).")]
        List<int> playerIds,
        [Description("Listed or NotSet. Leave out to keep the players' transfer status.")]
        string? transferStatus = null,
        [Description("Listed, NotSet or Unavailable. Leave out to keep the players' loan status.")]
        string? loanStatus = null,
        [Description("False (the default) only checks. True changes the statuses: only once the user has agreed.")]
        bool apply = false,
        [Description(PlanTokenQuery.ArgumentDescription)]
        string? planToken = null,
        [Description("Optional with the planToken: the number of players the dry run listed (its count); the apply is refused if it differs.")]
        int? expectedPlayers = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var response = await http.PostAsJsonAsync(
            $"/api/v1/transfers/status?{PlanTokenQuery.Of(apply, planToken)}",
            new { playerIds, transferStatus, loanStatus, expectedPlayers }, cancellationToken);

        return await response.ReadWriteReportOrError("get_squad", cancellationToken);
    }
}
