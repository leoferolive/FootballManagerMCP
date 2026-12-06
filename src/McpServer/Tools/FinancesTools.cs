using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class FinancesTools
{
    [McpServerTool(Name = "get_finances", Title = "Club finances", ReadOnly = true, OpenWorld = false)]
    [Description("Get the user's club's finances from their running Football Manager 27 save, read live from the game, " +
                 "changing nothing: the transfer budget (transferBudget.initial: what the season started with; " +
                 "transferBudget.remaining and .total when the game answers them), the wage budget (wageBudget.remaining, " +
                 "plus .total when the game answers it), what the wages cost (wageBudget.currentSpending, and " +
                 "wageBudget.committedSpending counting contracts already agreed), budget the user bought from one budget " +
                 "for the other (purchased), the club's overall balance and the transfer fees paid last year. Each value is " +
                 "{ amount, display }: amount is the raw number the game keeps and display is the game's own text in the " +
                 "user's currency and period (e.g. '18m R$ p/m', where m is a thousand), which the game has only for " +
                 "wageBudget.remaining; the others have amount only. THE UNIT OF amount IS NOT CONFIRMED (rawUnit says so): " +
                 "the working hypothesis is pounds sterling, wages per week, which is NOT the user's currency or period. " +
                 "Never show an amount as money in the user's currency, never compare it with a figure in another unit, and " +
                 "use display whenever there is one; if the user needs a number, say it's the game's raw figure of unconfirmed " +
                 "unit. A value the game didn't answer is left out of the JSON (with a warning), never a zero: in particular transferBudget.remaining " +
                 "can be absent, and then it must not be worked out from transferBudget.initial. If canViewBudgets is false the " +
                 "board hides the budgets: transferBudget comes as {} and wageBudget keeps only the spending (not yet confirmed live); an unanswered canViewBudgets is left out and treated as visible. Use it to check what the club can afford before " +
                 "discussing a signing or a contract. Returns an error when the game isn't running or no save is loaded.")]
    public static async Task<string> GetFinances(IHttpClientFactory httpFactory, CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var response = await http.GetAsync("/api/v1/club/finances", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
