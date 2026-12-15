using FootballManager.Domain.Common;
using FootballManager.Domain.Finances;
using FootballManager.Infrastructure.Dtos.Finances;

namespace FootballManager.Infrastructure.Mappings;

// The finance screens' lists and sections as the domain keeps them (port of upstream f40520b). The game ends some lists with a
// row of them all, named in its display language ("General"), so it's told apart by what it holds, not by its name. A screen
// the game doesn't let the user's manager see (its flag false) is left out; a flag the game didn't answer hides nothing.
internal static class FinanceRows
{
    /// <summary>Adds to <paramref name="finances"/> what the details read gave; the clauses come with their players.</summary>
    public static void AddDetails(ClubFinances finances, BridgeFinanceDetailsDto details, IEnumerable<BridgeClausePlayerDto>? clausePlayers)
    {
        if (details.CanViewReport != false)
        {
            finances.TransferSpendingThisSeason = Money.Of(details.TransferSpending);
            finances.ThisSeason = new FinancePeriod
            {
                Income = Money.Of(details.IncomeThisSeason),
                Expenditure = Money.Of(details.ExpenditureThisSeason),
                ProfitLoss = Profit(details.IncomeThisSeason, details.ExpenditureThisSeason),
                IncomeLines = details.CanViewIncome != false ? Lines(details.IncomeLines) : [],
                ExpenditureLines = details.CanViewExpenditure != false ? Lines(details.ExpenditureLines) : []
            };
            finances.LastSeason = new FinancePeriod
            {
                Income = Money.Of(details.IncomeLastSeason),
                Expenditure = Money.Of(details.ExpenditureLastSeason),
                ProfitLoss = Profit(details.IncomeLastSeason, details.ExpenditureLastSeason)
            };
        }

        var clauses = details.CanViewClauses != false ? Clauses(clausePlayers ?? []) : [];

        if (details.CanViewDebts != false)
        {
            finances.Debts = new ClubDebts
            {
                Total = Money.Of(details.TotalDebt),
                Net = Money.Of(details.NetDebt),
                TransferDebt = Money.Of(details.TransferDebt),
                Loans = Loans(details.Loans),
                Instalments = clauses.Where(clause => clause.PaymentsLeft is not null).ToList()
            };
        }

        finances.TransferClauses = clauses.Where(clause => clause.PaymentsLeft is null).ToList();

        if (details.CanViewWages != false && details.WagesScreen is { } screen)
        {
            var wages = finances.WageBudget;
            wages.UsedPercentage = screen.WageBudgetPercentage is { } used ? Math.Round(used, 1) : null;
            wages.NextSeasonBudget = Money.Of(null, Text(screen.NextSeasonWageBudgetValueWithText));
            wages.BySquadStatus = SquadStatuses(screen.PlayerTypeWageData);

            // The game's own text for figures the budget read has only as numbers.
            wages.Total = WithText(wages.Total, screen.CurrentWageBudgetValueWithText);
            wages.CurrentSpending = WithText(wages.CurrentSpending, screen.CurrentWageTotalValueWithText);
            wages.CommittedSpending = WithText(wages.CommittedSpending, screen.CommittedWageTotalValueWithText);
        }

        if (details.CanViewProjections != false)
        {
            finances.Projections = Projections(details);
        }
    }

    /// <summary>The breakdown's lines with money in them, largest first.</summary>
    public static List<FinanceLine> Lines(List<BridgeFinanceLineDto>? lines)
    {
        return (lines ?? [])
            .Where(line => line.PropertyValue is not null and not 0 && !string.IsNullOrWhiteSpace(line.Name))
            .OrderByDescending(line => line.PropertyValue)
            .Select(line => new FinanceLine
            {
                Name = line.Name!,
                Amount = Money.Of(line.PropertyValue, Text(line.DisplayValue)),
                Percentage = Round(line.Percentage),
                MonthOnMonthChange = Round(line.MonthToMonthPercentage)
            })
            .ToList();
    }

    /// <summary>The loans; the summary row of them all is the one without dates.</summary>
    public static List<ClubLoan> Loans(List<BridgeLoanDto>? rows)
    {
        return (rows ?? [])
            .Where(row => row.HasStartDate == true && !string.IsNullOrWhiteSpace(row.Title))
            .Select(row => new ClubLoan
            {
                Title = row.Title!,
                Borrowed = Money.Of(row.PropertyValue, Text(row.OriginalDebt)),
                Remaining = Money.Of(null, Text(row.RemainingDebt)),
                MonthlyRepayment = Money.Of(null, Text(row.PayablePerMonth)),
                Interest = Text(row.Interest),
                StartDate = row.HasStartDate == true && !Blank(row.StartDate) ? row.StartDate : null,
                EndDate = row.HasEndDate == true && !Blank(row.EndDate) ? row.EndDate : null
            })
            .ToList();
    }

    /// <summary>
    /// The squad statuses some player has. The row of them all comes last, its players and wages adding up the
    /// others' (only the last is checked: with every player on one status, that status's row adds up the rest too).
    /// </summary>
    public static List<SquadStatusWages> SquadStatuses(List<BridgeSquadStatusWagesDto>? rows)
    {
        var all = rows ?? [];
        var total = all.Count > 1 && IsTotal(all[^1], all) ? all[^1] : null;

        return all
            .Where(row => row.Quantity > 0 && !string.IsNullOrWhiteSpace(row.Name) && !ReferenceEquals(row, total))
            .Select(row => new SquadStatusWages
            {
                SquadStatus = row.Name!,
                Players = row.Quantity ?? 0,
                Total = Money.Of(row.TotalBasicWageValue, Text(row.TotalBasicWage)),
                Average = Money.Of(null, Text(row.AverageBasicWage)),
                Highest = Money.Of(null, Text(row.HighestBasicWage)),
                AdvisedMaximum = Money.Of(null, Text(row.AdvisedMaxBasicWage)),
                IsOverWages = row.IsOverWages == true
            })
            .ToList();
    }

    /// <summary>The end of this season and the next two, as the balance projection names them.</summary>
    public static List<FinanceProjection> Projections(BridgeFinanceDetailsDto details)
    {
        return Enumerable.Range(0, 3)
            .Select(season => (Season: Point(details.BalanceProjection, season)?.ThisSeason, Index: season))
            .Where(season => !string.IsNullOrWhiteSpace(season.Season))
            .Select(season => new FinanceProjection
            {
                Season = season.Season!,
                Balance = Money.Of(Point(details.BalanceProjection, season.Index)?.PropertyValue),
                ProfitLoss = Money.Of(Point(details.ProfitLossProjection, season.Index)?.PropertyValue),
                Turnover = Money.Of(Point(details.TurnoverProjection, season.Index)?.PropertyValue),
                TransferBudget = Money.Of(Point(details.TransferBudgetProjection, season.Index)?.PropertyValue)
            })
            .ToList();
    }

    // Each clause with the player of its row. Two clauses with the game's own numbers are two clauses even when they read the same
    // (live: a player's 20 % sell-on twice, ids 5 and 6, which the game's screen counts as two); only one that comes with no number is
    // told from another by what it says, so a clause listed twice without one is given once.
    public static List<TransferClause> Clauses(IEnumerable<BridgeClausePlayerDto> players)
    {
        return players
            .SelectMany(player => (player.Clauses ?? []).Select(clause => (clause.Id, Clause: new TransferClause
            {
                PlayerId = player.Id,
                Player = player.Name ?? string.Empty,
                Kind = Text(clause.ClauseDescriptionTitle) ?? string.Empty,
                Value = Text(clause.ClauseValueString),
                PaymentsLeft = clause.ClauseNumberPaymentsLeft > 0 ? clause.ClauseNumberPaymentsLeft : null,
                MonthsLeft = clause.ClauseNumberMonthsLeft > 0 ? clause.ClauseNumberMonthsLeft : null,
                IsPaidByClub = clause.HumanIsBuying == true,
                Details = OneLine(clause.ClauseDescriptionString)
            })))
            .Where(item => item.Clause.Kind.Length > 0)
            .DistinctBy(item => (item.Id, item.Clause.PlayerId, item.Clause.Kind, item.Clause.Value, item.Clause.Details, item.Clause.IsPaidByClub,
                item.Clause.PaymentsLeft, item.Clause.MonthsLeft))
            .Select(item => item.Clause)
            .ToList();
    }

    // The game's percentages come with many decimals (12.345678): one is what its screens show.
    private static decimal? Round(decimal? percentage)
    {
        return percentage is { } value ? Math.Round(value, 1) : null;
    }

    private static MoneyValue? Profit(decimal? income, decimal? expenditure)
    {
        return income is { } earned && expenditure is { } spent ? Money.Of(earned - spent) : null;
    }

    // Keeps the amount the budget read gave and adds the game's text from the wages screen; makes a value only the screen has.
    private static MoneyValue? WithText(MoneyValue? value, string? text)
    {
        var shown = Text(text);

        if (shown is null)
        {
            return value;
        }

        return value is null ? Money.Of(null, shown) : new MoneyValue { Amount = value.Amount, Display = value.Display ?? shown };
    }

    private static bool IsTotal(BridgeSquadStatusWagesDto row, List<BridgeSquadStatusWagesDto> all)
    {
        var others = all.Where(other => !ReferenceEquals(other, row)).ToList();

        return others.Count > 0
               && row.Quantity == others.Sum(other => other.Quantity ?? 0)
               && row.TotalBasicWageValue == others.Sum(other => other.TotalBasicWageValue ?? 0);
    }

    private static BridgeProjectionPointDto? Point(BridgeProjectionDto? projection, int season)
    {
        return season switch
        {
            0 => projection?.ProjectionEndOfSeasonOne,
            1 => projection?.ProjectionEndOfSeasonTwo,
            _ => projection?.ProjectionEndOfSeasonThree
        };
    }

    private static string? Text(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    // Long details come over several lines: one line reads as well.
    private static string? OneLine(string? text)
    {
        return Text(text) is { } value
            ? string.Join(' ', value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            : null;
    }

    // The game dates what never happened 1 January 1900.
    private static bool Blank(string? date)
    {
        return string.IsNullOrWhiteSpace(date) || date.Contains("1900", StringComparison.Ordinal);
    }
}
