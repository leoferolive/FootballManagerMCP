using System.Globalization;
using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Text;
using FootballManager.Domain.Matches;

namespace FootballManager.Application.Services;

public interface IMatchesService
{
    Task<Result<SeasonMatches>> GetMatchesAsync(
        bool includeFriendlies = false,
        int? last = null,
        string? competition = null,
        string? from = null,
        string? to = null,
        bool includeUpcoming = true,
        CancellationToken cancellationToken = default);

    Task<Result<MatchDetail>> GetMatchAsync(string date, CancellationToken cancellationToken = default);
}

public class MatchesService(IMatchesGameClient gameClient) : IMatchesService
{
    public const string DateFormat = "yyyy-MM-dd";

    public async Task<Result<SeasonMatches>> GetMatchesAsync(
        bool includeFriendlies = false,
        int? last = null,
        string? competition = null,
        string? from = null,
        string? to = null,
        bool includeUpcoming = true,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<ValidationError>();

        if (last is < 1)
        {
            errors.Add(new ValidationError(nameof(last), ["Must be at least 1."]));
        }

        var fromDay = ParseDay(nameof(from), from, errors);
        var toDay = ParseDay(nameof(to), to, errors);

        if (fromDay > toDay)
        {
            errors.Add(new ValidationError(nameof(from), [$"Must not be after 'to' ({to})."]));
        }

        if (errors.Count > 0)
        {
            return Result.Fail<SeasonMatches>(errors);
        }

        TeamFixtures fixtures;

        try
        {
            fixtures = await gameClient.GetFixturesAsync(cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<SeasonMatches>(new GameUnavailableError(exception.Message));
        }

        var named = string.IsNullOrWhiteSpace(competition) ? null : ResolveCompetition(competition, fixtures.Fixtures);

        if (named?.IsFailed == true)
        {
            return named.ToResult<SeasonMatches>();
        }

        // Friendlies never count towards the record; they're only listed when asked for.
        var competitive = fixtures.Fixtures.Where(f => f.IsPlayed && !f.IsFriendly).ToList();

        bool InScope(MatchSummary match) =>
            (named is null || match.Competition == named.Value)
            && (fromDay is null || match.Date >= fromDay)
            && (toDay is null || match.Date <= toDay);

        var played = fixtures.Fixtures.Where(f => f.IsPlayed && (includeFriendlies || !f.IsFriendly) && InScope(f)).ToList();

        if (last is { } count && played.Count > count)
        {
            // The most recent by date, whatever order the game listed them in; the list keeps its own order.
            var keep = played.OrderBy(f => f.Date).TakeLast(count).ToHashSet();
            played = played.Where(keep.Contains).ToList();
        }

        var filtered = last is not null || named is not null || fromDay is not null || toDay is not null;

        var overall = MatchRecord.Of(competitive);
        var warnings = new List<string>(fixtures.Warnings);

        if (overall.MatchesWithExpectedGoals < overall.Played)
        {
            warnings.Add(
                $"The game didn't send xG for {overall.Played - overall.MatchesWithExpectedGoals} of {overall.Played} matches, so the " +
                "xG of the record covers only the others (absent when none has it; if the game was just busy, ask again).");
        }

        return Result.Ok(new SeasonMatches
        {
            TeamName = fixtures.TeamName,
            Overall = overall,
            Home = MatchRecord.Of(competitive.Where(f => f.Venue == Venue.Home)),
            Away = MatchRecord.Of(competitive.Where(f => f.Venue == Venue.Away)),
            FilteredRecord = filtered ? MatchRecord.Of(played.Where(f => !f.IsFriendly)) : null,
            Played = played,
            Upcoming = includeUpcoming ? fixtures.Fixtures.Where(f => !f.IsPlayed && InScope(f)).ToList() : [],
            Warnings = warnings
        });
    }

    private static DateOnly? ParseDay(string name, string? value, List<ValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return day;
        }

        errors.Add(new ValidationError(name, [$"Use the date as {DateFormat}, e.g. 2026-10-11."]));
        return null;
    }

    // The game's own spelling, in its language, ignoring case and accents; a part of the name is enough when it's unambiguous.
    private static Result<string> ResolveCompetition(string competition, List<MatchSummary> fixtures)
    {
        var known = fixtures.Select(f => f.Competition).OfType<string>().Distinct().ToList();
        var wanted = GameNames.Normalise(competition);
        var exact = known.Where(name => GameNames.Normalise(name) == wanted).ToList();
        var close = exact.Count > 0 ? exact : known.Where(name => GameNames.Normalise(name).Contains(wanted)).ToList();

        return close.Count switch
        {
            1 => Result.Ok(close[0]),
            > 1 => Result.Fail<string>(new ValidationError(nameof(competition),
                [$"'{competition}' matches several competitions: {string.Join(", ", close)}. Use the full name."])),
            _ => Result.Fail<string>(new ValidationError(nameof(competition),
                [$"No competition called '{competition}' among this season's matches (names are in the game's language). " +
                 $"Those with matches: {string.Join(", ", known)}."]))
        };
    }

    public async Task<Result<MatchDetail>> GetMatchAsync(string date, CancellationToken cancellationToken = default)
    {
        if (!DateOnly.TryParseExact(date, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return Result.Fail<MatchDetail>(new ValidationError(nameof(date), [$"Use the match date as {DateFormat}, e.g. 2026-10-11."]));
        }

        MatchDetail? match;

        try
        {
            match = await gameClient.GetMatchAsync(day, cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<MatchDetail>(new GameUnavailableError(exception.Message));
        }

        return match is null
            ? Result.Fail<MatchDetail>(new EntityDoesNotExistError($"No match was played on {date}. Use a date listed by get_matches."))
            : Result.Ok(match);
    }
}
