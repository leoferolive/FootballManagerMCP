using System.Globalization;
using FluentResults;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Common;
using FootballManager.Domain.CostBenefit;
using FootballManager.Domain.Percentiles;
using FootballManager.Domain.Players;

namespace FootballManager.Application.Services;

public interface ICostBenefitService
{
    /// <summary>The user's squad: performance percentiles set beside wage, contract end and age. Reads only.</summary>
    Task<Result<SquadCostBenefit>> GetSquadCostBenefitAsync(CostBenefitQuery query, CancellationToken cancellationToken = default);
}

/// <param name="Players">FM ids from the squad to include; null or empty for the whole squad.</param>
/// <param name="Competition">As for percentiles (the peers' competition); null for the user's league.</param>
/// <param name="PositionGroup">As for percentiles; null for each player's default group.</param>
/// <param name="MinMinutes">As for percentiles; null for its default.</param>
/// <param name="Metrics">The stats the performance score averages; null for each group's default set.</param>
/// <param name="Squad">
/// Another squad of the user's club (key, id or name, as for get_squad); null for the first team. Its players are ranked against the
/// peers of the user's league (or of <paramref name="Competition"/>), and wages are ranked within that squad.
/// </param>
public sealed record CostBenefitQuery(
    IReadOnlyList<int>? Players = null,
    string? Competition = null,
    string? PositionGroup = null,
    int? MinMinutes = null,
    IReadOnlyList<string>? Metrics = null,
    string? Squad = null);

// Performance is the mean of a player's percentiles (the same ones get_player_percentiles gives, so his peers are the
// players of his position group in the competition). Cost is only what the game gave for the user's own squad: his wage,
// contract end and value text. The cost is the wage the club pays; when the game gives none ("N/D") but the whole contract's
// wage is known, that one is used and the player is flagged (wageBasis). The wage is only ever used as a rank and as a ratio
// against the squad's median wage (the unit cancels) and shown next to the game's own text; no currency is claimed.
public class CostBenefitService(ISquadService squadService, IPercentilesService percentilesService) : ICostBenefitService
{
    /// <summary>A contract with this many months left or fewer counts as expiring.</summary>
    public const int ExpiringMonths = 6;

    private const string NotInClubsPrefix = "Not in the clubs of ";

    /// <summary>Under this many known wages in the squad, a wage's rank isn't given.</summary>
    public const int MinWages = 5;

    /// <summary>Under this many scored players in a pool (a position group, else the squad), a score's rank isn't given.</summary>
    public const int MinRanked = 5;

    public async Task<Result<SquadCostBenefit>> GetSquadCostBenefitAsync(CostBenefitQuery query, CancellationToken cancellationToken = default)
    {
        var other = !string.IsNullOrWhiteSpace(query.Squad);

        // Another squad's players are in no league's clubs, so their season numbers (every stat group) are read with them and ranked
        // against the user's league. The first team, by default, is read as ever: no extra reads.
        var squad = other
            ? await squadService.GetSquadAsync(
                includeStats: true, statGroups: Enum.GetNames<PlayerStatGroup>(), includeContracts: true, squad: query.Squad, cancellationToken: cancellationToken)
            : await squadService.GetSquadAsync(includeContracts: true, cancellationToken: cancellationToken);

        if (squad.IsFailed)
        {
            return squad.ToResult<SquadCostBenefit>();
        }

        var all = squad.Value.Players;
        var warnings = new List<string>(squad.Value.Warnings ?? []);
        var otherSquad = other && squad.Value.SquadKey is not null;

        if (otherSquad)
        {
            warnings.Add(
                $"Squad {squad.Value.SquadKey}: wage ranks and the median are within this squad, and performance is set against the first teams of the peers' league " +
                "(the game doesn't say which division this squad plays in, and youth leagues often lack detailed numbers), so read performanceScore as rough.");
        }

        // The yardstick is the whole squad's, whatever players were asked for.
        var wages = all.Select(p => CostWage(p)?.Wage.Amount).OfType<decimal>().ToList();
        var median = Median(wages);
        var wageValues = wages.Select(w => (double)w).ToList();
        var chosen = all;

        if (query.Players is { Count: > 0 } ids)
        {
            var unknown = ids.Except(all.Select(p => p.Id)).ToList();
            chosen = all.Where(p => ids.Contains(p.Id)).ToList();

            if (unknown.Count > 0)
            {
                warnings.Add($"No player with id {string.Join(", ", unknown)} is in the squad, so they're left out. Ids come from get_squad.");
            }
        }

        if (chosen.Count == 0)
        {
            return Result.Fail<SquadCostBenefit>(new ValidationError("players", ["The squad has no players to look at."]));
        }

        // One read of the peer pool for the WHOLE squad, whoever was asked for: the same peers for all, its warnings said once,
        // and the squad to rank each player's score in (so a single player still gets a rank and a gap).
        var percentiles = await percentilesService.GetPercentilesForManyAsync(
            new PercentilesQuery(
                all.Select(p => p.Id).ToList(), query.Competition, query.PositionGroup, query.MinMinutes, query.Metrics,
                External: otherSquad ? all : null),
            cancellationToken);

        if (percentiles.IsFailed)
        {
            return percentiles.ToResult<SquadCostBenefit>();
        }

        var last = percentiles.Value;
        var ranked = last.Players.ToDictionary(p => p.PlayerId);
        // The percentile read warns about every squad player it couldn't place (loaned out, say): only those asked for are said.
        warnings.AddRange(last.Warnings.Where(w => !w.StartsWith(NotInClubsPrefix, StringComparison.Ordinal) && !warnings.Contains(w)));
        var wanted = chosen.Select(p => p.Id).ToHashSet();
        var missing = last.NotFound.Where(wanted.Contains).ToList();

        if (missing.Count > 0)
        {
            warnings.Add(
                $"{NotInClubsPrefix}{last.Competition}: {string.Join(", ", missing)}. They have no performance score, " +
                "rank or gap (loaned out or in another competition, say).");
        }

        var report = new SquadCostBenefit { Competition = "", MinMinutes = 0 };

        report.Competition = last.Competition;
        report.Date = last.Date;
        report.MinMinutes = last.MinMinutes;
        report.SquadMedianWage = median is { } m ? new MoneyValue { Amount = m } : null;
        report.Warnings = warnings;

        var today = last.Date is { } text && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : (DateOnly?)null;

        var built = all.Select(player => Build(player, ranked.GetValueOrDefault(player.Id), median, wageValues, today)).ToList();
        RankPerformance(built);

        var fallback = built.Where(p => p.WageBasis == WageBases.FullContract && wanted.Contains(p.PlayerId)).Select(p => p.Name).ToList();
        var outside = built.Count(p => p.WageBasis == WageBases.FullContract && !wanted.Contains(p.PlayerId));

        if (fallback.Count > 0)
        {
            report.Warnings.Add(
                $"The game gave no wage the club pays (N/D) for {string.Join(", ", fallback)}: their cost is the whole contract's wage " +
                "(wageBasis fullContract), which may differ from what the club pays and counts in the squad's ranks and median all the same." +
                (outside > 0 ? $" {outside} more player(s) outside the ones asked for are in the same case and shift those ranks too." : ""));
        }
        else if (outside > 0)
        {
            report.Warnings.Add(
                $"{outside} player(s) outside the ones asked for have no wage the club pays (N/D) and count with the whole contract's " +
                "wage in the squad's ranks and median.");
        }

        report.Players = built.Where(p => wanted.Contains(p.PlayerId)).ToList();

        if (median is null)
        {
            report.Warnings.Add("No player of the squad has a wage above zero from the game, so no cost ratio could be worked out.");
        }

        if (today is null)
        {
            report.Warnings.Add("The game's date wasn't read, so contractMonthsLeft and expiringSoon are left out.");
        }

        return Result.Ok(report);
    }

    internal static PlayerCostBenefit Build(Player player, PlayerPercentiles? ranked, decimal? median, List<double> wages, DateOnly? today)
    {
        var cost = CostWage(player);
        var wage = cost?.Wage.Amount;
        var item = new PlayerCostBenefit
        {
            PlayerId = player.Id,
            Name = player.Name,
            Age = player.Age,
            AgeStage = player.Age is { } age ? AgeStages.Of(age) : null,
            Wage = cost?.Wage ?? player.Contract?.Wage,
            WageBasis = cost?.Basis,
            Value = player.Contract?.Value,
            ContractEndDate = player.Contract?.EndDate,
            CostConfidence = wage is null ? "unknown" : "known"
        };

        if (ranked is null)
        {
            item.PerformanceNote = "Not among the clubs of the competition the peers come from, so he has no percentiles.";
        }
        else
        {
            item.PositionGroup = ranked.PositionGroup;
            item.Minutes = ranked.Minutes;
            item.PerformanceNote = ranked.Excluded ?? ranked.Note;

            // A stat every peer has the same value in (an untracked league) says nothing: left out of the mean.
            var informative = ranked.Metrics.Where(m => m.Percentile is not null && !m.AllEqual).Select(m => m.Percentile!.Value).ToList();
            var flat = ranked.Metrics.Count(m => m.Percentile is not null && m.AllEqual);

            if (informative.Count > 0)
            {
                item.MetricsUsed = informative.Count;
                item.PerformanceScore = informative.Average();
            }

            if (flat > 0)
            {
                item.PerformanceNote = string.Join(" ", new[] { item.PerformanceNote, $"{flat} stat(s) left out: every peer has the same value (the game doesn't track them in this league)." }.Where(n => n is not null));
            }
        }

        if (wage is { } amount && median is { } typical)
        {
            item.WageVsSquadMedian = (double)(amount / typical);

            if (wages.Count >= MinWages)
            {
                item.WagePercentileInSquad = PercentileMath.Rank(wages, (double)amount, lowerIsBetter: false);
            }
        }

        if (today is { } day && player.Contract?.EndDate is { } end
            && DateOnly.TryParseExact(end, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var endDate))
        {
            item.ContractMonthsLeft = MonthsBetween(day, endDate);
            item.ExpiringSoon = item.ContractMonthsLeft <= ExpiringMonths;
        }

        return item;
    }

    // The score is a mean of percentiles, which bunches toward 50, so it is ranked among the squad's scored players before it
    // is set against the wage's rank: within the player's own position group when it has MinRanked scored players, else among
    // the whole squad's (the basis is said per player). Without MinRanked of those, no rank and no gap.
    internal static void RankPerformance(List<PlayerCostBenefit> players)
    {
        var scored = players.Where(p => p.PerformanceScore is not null).ToList();

        var groups = scored.GroupBy(p => p.PositionGroup).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var item in scored)
        {
            var group = groups[item.PositionGroup];
            var (pool, basis) = group.Count >= MinRanked
                ? (group, $"position group {item.PositionGroup}")
                : (scored, "the whole squad");

            if (pool.Count < MinRanked)
            {
                continue;
            }

            item.PerformancePercentileInSquad = PercentileMath.Rank(
                pool.Select(p => p.PerformanceScore!.Value).ToList(), item.PerformanceScore!.Value, lowerIsBetter: false);
            item.PerformanceRankBasis = basis;

            if (item.WagePercentileInSquad is { } wageRank)
            {
                item.ValueGap = item.PerformancePercentileInSquad - wageRank;
            }
        }
    }

    // A wage counts as known when the game sent a raw amount above zero: what the club pays, else (the game says "N/D") the
    // whole contract's wage, flagged as such. The fallback is only safe when the club's wage was answered: if it is pending or
    // rejected, a missing wage is unknown, not N/D. Other half-sent values of the contract don't matter for the cost.
    internal static (MoneyValue Wage, string Basis)? CostWage(Player player)
    {
        return CostWage(player.Contract, player.ClubWageUnanswered);
    }

    internal static (MoneyValue Wage, string Basis)? CostWage(PlayerContract? contract, bool clubWageUnanswered)
    {
        if (contract?.Wage is { Amount: > 0 } paid)
        {
            return (paid, WageBases.Club);
        }

        if (clubWageUnanswered)
        {
            return null;
        }

        return contract?.FullWage is { Amount: > 0 } full ? (full, WageBases.FullContract) : null;
    }

    /// <summary>Whole months from one date to a later one (a part month doesn't count); 0 when the end isn't after the start.</summary>
    internal static int MonthsBetween(DateOnly from, DateOnly to)
    {
        if (to <= from)
        {
            return 0;
        }

        var months = (to.Year - from.Year) * 12 + to.Month - from.Month;
        return to.Day < from.Day ? months - 1 : months;
    }

    internal static decimal? Median(List<decimal> values)
    {
        if (values.Count == 0)
        {
            return null;
        }

        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
