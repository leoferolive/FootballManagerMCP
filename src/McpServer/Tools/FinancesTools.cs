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
                 "wageBudget.remaining; the others (balance, budgets, season totals, projections, transferSpendingThisSeason) have amount only: the game has no text for them (its properties for them stay pending), so they are never shown in the user's currency here. amount is in pounds sterling (wages per week, the balance, the remaining transfer budget, the transfer spending and the projections were verified live against the game's display: display = raw x the save's exchange rate, 6.216 in a R$ save; see rawUnit): " +
                 "NOT the user's currency or period (in a R$ save the display is about 27 times the raw wage: exchange rate times 4.33 weeks per month; the factor depends on the save's currency). " +
                 "Never show an amount as money in the user's currency, never compare it with a figure in another unit, and " +
                 "use display whenever there is one; to quote a figure that has only amount, convert it with the exchange rate of the save (a wage's display against its amount gives it, per week times 4.33 per month) and say it was converted, or give the raw figure as pounds. A value the game didn't answer is left out of the JSON (with a warning), never a zero: in particular transferBudget.remaining " +
                 "can be absent, and then it must not be worked out from transferBudget.initial. If canViewBudgets is false the " +
                 "board hides the budgets: transferBudget comes as {} and wageBudget keeps only the spending (not yet confirmed live); an unanswered canViewBudgets is left out and treated as visible. Use it to check what the club can afford before " +
                 "discussing a signing or a contract. Returns an error when the game isn't running or no save is loaded.")]
    public static async Task<string> GetFinances(
        IHttpClientFactory httpFactory,
        [Description("Also read the finance screens' detail (two more reads, a few KB): 'thisSeason' and 'lastSeason' (income and expenditure " +
                     "{amount, display} and profitLoss, with this season's income and expenditure lines largest first, each with its " +
                     "share and the game's change on the previous month), 'transferSpendingThisSeason', 'debts' (total, net, " +
                     "transferDebt: what the club owes other clubs less what they owe it, below zero when it is owed more; each loan " +
                     "with what was borrowed, what is left, the monthly repayment, interest and dates; and 'instalments', the " +
                     "transfer fees paid in several payments, by the club (isPaidByClub) or to it, with the payments left and the " +
                     "game's line on the next one), 'transferClauses' (sell-ons, fees after so many appearances, bonuses, buy-backs), " +
                     "'projections' (the game's balance, profit or loss, turnover and transfer budget at the end of this season and " +
                     "the next two) and, in wageBudget: usedPercentage, nextSeasonBudget (the game's text only) and bySquadStatus " +
                     "(the wages of each squad status with the most the game advises paying a player of it: it bounds a renewal or " +
                     "a signing), and display texts for the wage totals. A screen the board hides is left out; the answer's " +
                     "warnings name what the game left unanswered.")]
        bool includeDetails = false,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var response = await http.GetAsync(includeDetails ? "/api/v1/club/finances?includeDetails=true" : "/api/v1/club/finances", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
