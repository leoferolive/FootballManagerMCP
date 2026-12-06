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
public sealed record CostBenefitQuery(
    IReadOnlyList<int>? Players = null,
    string? Competition = null,
    string? PositionGroup = null,
    int? MinMinutes = null,
    IReadOnlyList<string>? Metrics = null);

// Performance is the mean of a player's percentiles (the same ones get_player_percentiles gives, so his peers are the
// players of his position group in the competition). Cost is only what the game gave for the user's own squad: his wage,
// contract end and value text. The wage's raw unit is unconfirmed, so it is only ever used as a ratio against the squad's
// median wage (the unit cancels) and shown next to the game's own text; no currency is claimed.
public class CostBenefitService(ISquadService squadService, IPercentilesService percentilesService) : ICostBenefitService
{
    /// <summary>A contract with this many months left or fewer counts as expiring.</summary>
    public const int ExpiringMonths = 6;

    public async Task<Result<SquadCostBenefit>> GetSquadCostBenefitAsync(CostBenefitQuery query, CancellationToken cancellationToken = default)
    {
        var squad = await squadService.GetSquadAsync(includeContracts: true, cancellationToken: cancellationToken);

        if (squad.IsFailed)
        {
            return squad.ToResult<SquadCostBenefit>();
        }

        var all = squad.Value.Players;
        var warnings = new List<string>(squad.Value.Warnings ?? []);

        // The yardstick is the whole squad's, whatever players were asked for.
        var median = Median(all.Select(KnownWage).OfType<decimal>().ToList());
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

        var report = new SquadCostBenefit { Competition = "", MinMinutes = 0 };
        var ranked = new Dictionary<int, PlayerPercentiles>();
        PercentileReport? last = null;

        foreach (var chunk in chosen.Select(p => p.Id).Chunk(PercentilesService.MaxPlayers))
        {
            var percentiles = await percentilesService.GetPercentilesAsync(
                new PercentilesQuery(chunk, query.Competition, query.PositionGroup, query.MinMinutes, query.Metrics), cancellationToken);

            if (percentiles.IsFailed)
            {
                return percentiles.ToResult<SquadCostBenefit>();
            }

            last = percentiles.Value;

            foreach (var player in last.Players)
            {
                ranked[player.PlayerId] = player;
            }

            warnings.AddRange(last.Warnings.Where(w => !warnings.Contains(w)));
        }

        report.Competition = last!.Competition;
        report.Date = last.Date;
        report.MinMinutes = last.MinMinutes;
        report.SquadMedianWage = median is { } m ? new MoneyValue { Amount = m } : null;
        report.Warnings = warnings;

        var today = last.Date is { } text && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : (DateOnly?)null;

        foreach (var player in chosen)
        {
            report.Players.Add(Build(player, ranked.GetValueOrDefault(player.Id), median, today));
        }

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

    internal static PlayerCostBenefit Build(Player player, PlayerPercentiles? ranked, decimal? median, DateOnly? today)
    {
        var wage = KnownWage(player);
        var item = new PlayerCostBenefit
        {
            PlayerId = player.Id,
            Name = player.Name,
            Age = player.Age,
            AgeStage = player.Age is { } age ? AgeStages.Of(age) : null,
            Wage = player.Contract?.Wage,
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

            var percentiles = ranked.Metrics.Where(m => m.Percentile is not null).Select(m => m.Percentile!.Value).ToList();

            if (percentiles.Count > 0)
            {
                item.MetricsUsed = percentiles.Count;
                item.PerformanceScore = percentiles.Average();
            }
        }

        if (wage is { } amount && median is { } typical)
        {
            item.WageVsSquadMedian = (double)(amount / typical);

            if (item.PerformanceScore is { } score)
            {
                item.PerformancePerWage = score / item.WageVsSquadMedian;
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

    // A wage counts as known when the game sent a raw amount above zero and the contract wasn't half-sent.
    private static decimal? KnownWage(Player player)
    {
        return !player.ContractIncomplete && player.Contract?.Wage?.Amount is > 0 and var amount ? amount : null;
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
