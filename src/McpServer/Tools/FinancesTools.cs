using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class FinancesTools
{
    [McpServerTool(Name = "get_finances", Title = "Club finances", ReadOnly = true, OpenWorld = false)]
    [Description("Get the user's club's finances from their running Football Manager 27 save, read live from the game, " +
                 "changing nothing: the transfer budget (transferBudget.initial: what the season started with; " +
                 "transferBudget.remaining when the game answers it: it comes from the club's current transfer budget and has been checked live only once (value 0), so confirm it against the user's Clube > Finanças screen before telling the user a signing is unaffordable, and never infer it from initial), the wage budget (wageBudget.remaining, " +
                 "plus .total, which is currentSpending + remaining, checked live), what the wages cost (wageBudget.currentSpending, and " +
                 "wageBudget.committedSpending counting contracts already agreed), budget the user bought from one budget " +
                 "for the other (purchased), the club's overall balance and the transfer fees paid last year. Each value is " +
                 "{ amount, display }: amount is the raw number the game keeps and display is the game's own text in the " +
                 "user's currency and period (e.g. '18m R$ p/m', where m is a thousand), which the game has only for " +
                 "wageBudget.remaining; the others have amount only. amount is in pounds sterling (wages per week verified live against the game's display; the other figures are assumed to be in pounds too, not verified; see rawUnit): " +
                 "NOT the user's currency or period (in a R$ save the display is about 27 times the raw wage: exchange rate times 4.33 weeks per month; the factor depends on the save's currency). " +
                 "Never show an amount as money in the user's currency, never compare it with a figure in another unit, and " +
                 "use display whenever there is one; convert a raw amount only with care, saying it is the game's raw figure in pounds. A value the game didn't answer is left out of the JSON (with a warning), never a zero: in particular transferBudget.remaining " +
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
