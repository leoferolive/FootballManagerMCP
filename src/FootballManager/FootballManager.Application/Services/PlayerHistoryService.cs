using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.History;

namespace FootballManager.Application.Services;

public interface IPlayerHistoryService
{
    /// <summary>The newest seasons of 1 to <see cref="PlayerHistoryService.MaxPlayers"/> players, with a weighted rating and its trend.</summary>
    Task<Result<PlayerHistoryReport>> GetHistoryAsync(
        IReadOnlyList<int>? players, int? seasons = null, bool leagueOnly = true, CancellationToken cancellationToken = default);
}

public class PlayerHistoryService(IPlayerHistoryGameClient gameClient) : IPlayerHistoryService
{
    public const int MaxPlayers = 10;
    public const int DefaultSeasons = 3;
    public const int MaxSeasons = 10;

    /// <summary>A rating moves "up" or "down" when the newest season is at least this far from the older ones.</summary>
    public const double TrendThreshold = 0.1;
    public const int TrendMinAppearances = 5;

    public async Task<Result<PlayerHistoryReport>> GetHistoryAsync(
        IReadOnlyList<int>? players, int? seasons = null, bool leagueOnly = true, CancellationToken cancellationToken = default)
    {
        var ids = players?.Distinct().ToList() ?? [];

        if (ids.Count is < 1 or > MaxPlayers)
        {
            return Result.Fail<PlayerHistoryReport>(new ValidationError("players", [$"Give 1 to {MaxPlayers} player ids."]));
        }

        if (seasons is < 1 or > MaxSeasons)
        {
            return Result.Fail<PlayerHistoryReport>(new ValidationError("seasons", [$"The seasons run 1 to {MaxSeasons}."]));
        }

        try
        {
            var report = await gameClient.GetHistoryAsync(ids, seasons ?? DefaultSeasons, leagueOnly, cancellationToken);

            foreach (var player in report.Players)
            {
                player.WeightedAverageRating = WeightedRating(player.Seasons);
                player.RatingTrend = Trend(player.Seasons);
            }

            return Result.Ok(report);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<PlayerHistoryReport>(new GameUnavailableError(exception.Message));
        }
        catch (GameRejectedException exception)
        {
            return Result.Fail<PlayerHistoryReport>(new ValidationError("game", [exception.Message]));
        }
    }

    // The league rating of each entry weighted by its appearances; an entry without a rating or appearances doesn't count.
    internal static double? WeightedRating(IEnumerable<PlayerSeasonEntry> entries)
    {
        var rated = entries
            .Select(entry => entry.League)
            .Where(line => line is { AverageRating: > 0, Appearances: > 0 })
            .ToList();

        var games = rated.Sum(line => line.Appearances!.Value);
        return games == 0 ? null : Math.Round(rated.Sum(line => line.AverageRating!.Value * line.Appearances!.Value) / games, 2);
    }

    // The newest year against the older years together; entries come newest first. The newest year is the first entry's,
    // rated or not: a current season without games gives no trend, and doesn't hand the job to the one before it.
    internal static string? Trend(IReadOnlyList<PlayerSeasonEntry> entries)
    {
        if (entries.Count == 0)
        {
            return null;
        }

        var newestYear = entries[0].Year;
        var newestEntries = entries.Where(entry => entry.Year == newestYear).ToList();
        var olderEntries = entries.Where(entry => entry.Year != newestYear).ToList();

        // A newest season with a handful of games (it may be in progress) says nothing about a trend.
        var games = newestEntries.Sum(entry => entry.League is { AverageRating: > 0, Appearances: > 0 } line ? line.Appearances!.Value : 0);

        if (games < TrendMinAppearances
            || WeightedRating(newestEntries) is not { } newest
            || WeightedRating(olderEntries) is not { } older)
        {
            return null;
        }

        // Rounded, so that 7.10 against 7.00 is the 0.1 it looks like and not 0.0999999.
        return Math.Round(newest - older, 2) switch
        {
            >= TrendThreshold => "up",
            <= -TrendThreshold => "down",
            _ => "steady"
        };
    }
}
