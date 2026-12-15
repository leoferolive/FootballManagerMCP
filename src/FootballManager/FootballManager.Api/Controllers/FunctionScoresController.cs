using System.Globalization;
using Asp.Versioning;
using FluentResults;
using FootballManager.Api.Extensions;
using FootballManager.Api.Requests.FunctionScores;
using FootballManager.Api.Responses.FunctionScores;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.FunctionScores;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class FunctionScoresController(IFunctionScoresService scores) : ControllerBase
{
    /// <summary>
    /// Scores players 0-100 for a profile the caller gives (weights per metric, attribute or rating), against a pool: a league, the
    /// search, the shortlist, the recommendations, the squad or the players given. Reads only; no weight is held by the server.
    /// </summary>
    [HttpGet]
    public async Task<Results<Ok<FunctionScoreReportResponse>, Ok<PlayerTableResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] FunctionScoresRequest request,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<ValidationError>();
        var profile = Pairs(request.Profile, "profile", errors);
        var caps = Pairs(request.Caps, "caps", errors);
        var floors = Pairs(request.Floors, "floors", errors);
        var derived = Defined(request.Derived, errors);
        var ratios = Ratios(request.Ratios, errors);

        var result = errors.Count > 0
            ? Result.Fail<FunctionScoreReport>(errors)
            : await scores.GetScoresAsync(
                new FunctionScoresQuery(
                    profile, request.Players, request.Pool, request.Competition, request.PositionGroup, request.MinMinutes,
                    request.Normalization, caps, floors, request.Invert, request.Limit, request.ScanLimit, request.Refresh,
                    request.Format, request.Columns, request.ReadLimit, derived, request.ColumnPercentiles, ratios, request.MaxValue, request.MaxWage, request.Squad),
                cancellationToken);

        if (result.IsSuccess && result.Value.Table is { } table)
        {
            var csv = string.Equals(request.Format?.Trim(), "csv", StringComparison.OrdinalIgnoreCase);
            var report = result.Value;

            return TypedResults.Ok(new PlayerTableResponse
            {
                Format = csv ? "csv" : "table",
                Count = table.Rows.Count,
                Total = report.Scored > table.Rows.Count ? report.Scored : null,
                Pool = report.Pool,
                Normalization = report.Normalization,
                Competition = report.Competition,
                Date = report.Date,
                Columns = csv ? null : table.Columns,
                Rows = csv ? null : table.Rows,
                Csv = csv ? PlayerTableCsv.Write(table) : null,
                Warnings = report.Warnings.Count > 0 ? report.Warnings : null
            });
        }

        var mapped = result.ToGetResult<FunctionScoreReport, FunctionScoreReportResponse>(r => Lean(r.Adapt<FunctionScoreReportResponse>()));
        return mapped.Result is Ok<FunctionScoreReportResponse> ok ? ok : (ProblemHttpResult)mapped.Result;
    }

    // The answer is lean: lists with nothing in them are left out.
    private static FunctionScoreReportResponse Lean(FunctionScoreReportResponse report)
    {
        report.NotFound = report.NotFound is { Count: > 0 } ? report.NotFound : null;
        report.Warnings = report.Warnings is { Count: > 0 } ? report.Warnings : null;

        foreach (var player in report.Players)
        {
            player.Components = player.Components is { Count: > 0 } ? player.Components : null;
            player.Missing = player.Missing is { Count: > 0 } ? player.Missing : null;
        }

        return report;
    }

    // "name:metric:weight" per part of a metric the caller defines; the parts of one name are gathered. The weight is after the last colon,
    // the name before the first, so a metric key between them may be 'defending.interceptionsPer90'.
    private static Dictionary<string, IReadOnlyDictionary<string, double>>? Defined(List<string>? items, List<ValidationError> errors)
    {
        if (items is not { Count: > 0 })
        {
            return null;
        }

        var derived = new Dictionary<string, Dictionary<string, double>>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            var first = item.IndexOf(':', StringComparison.Ordinal);
            var last = item.LastIndexOf(':');

            if (first <= 0 || last <= first + 1
                || !double.TryParse(item[(last + 1)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var weight))
            {
                errors.Add(new ValidationError("derived", [$"'{item}' isn't 'name:metric:weight'."]));
                continue;
            }

            var name = item[..first].Trim();

            if (!derived.TryGetValue(name, out var parts))
            {
                derived[name] = parts = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            }

            if (!parts.TryAdd(item[(first + 1)..last].Trim(), weight))
            {
                errors.Add(new ValidationError("derived", [$"'{item[(first + 1)..last].Trim()}' is given twice for {name}."]));
            }
        }

        return derived.ToDictionary(d => d.Key, d => (IReadOnlyDictionary<string, double>)d.Value);
    }

    // "name:numerator/denominator[*scale]": the name before the first colon.
    private static Dictionary<string, string>? Ratios(List<string>? items, List<ValidationError> errors)
    {
        if (items is not { Count: > 0 })
        {
            return null;
        }

        var ratios = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            var first = item.IndexOf(':', StringComparison.Ordinal);

            if (first <= 0 || first == item.Length - 1)
            {
                errors.Add(new ValidationError("ratios", [$"'{item}' isn't 'name:numerator/denominator'."]));
            }
            else if (!ratios.TryAdd(item[..first].Trim(), item[(first + 1)..].Trim()))
            {
                errors.Add(new ValidationError("ratios", [$"'{item[..first].Trim()}' is given twice."]));
            }
        }

        return ratios;
    }

    // "key:number", the number after the last colon (keys have none, but 'attr.X' and 'a+b' are fine). A '+' that reached here as a
    // space (an unescaped plus in a query string) is read as the plus it was meant to be.
    private static Dictionary<string, double> Pairs(List<string>? items, string name, List<ValidationError> errors)
    {
        var pairs = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items ?? [])
        {
            var colon = item.LastIndexOf(':');

            if (colon <= 0 || !double.TryParse(item[(colon + 1)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                errors.Add(new ValidationError(name, [$"'{item}' isn't 'component:number'."]));
                continue;
            }

            var key = item[..colon].Trim().Replace(' ', '+');

            if (!pairs.TryAdd(key, number))
            {
                errors.Add(new ValidationError(name, [$"'{key}' is given twice."]));
            }
        }

        return pairs;
    }
}
