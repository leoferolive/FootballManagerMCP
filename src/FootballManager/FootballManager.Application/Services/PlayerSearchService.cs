using System.Globalization;
using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Scouting;

namespace FootballManager.Application.Services;

public interface IPlayerSearchService
{
    /// <summary>
    /// Checks a player search against what the game offers; runs it in the game's search screen only when
    /// <paramref name="apply"/> is set, replacing the filters it held.
    /// </summary>
    Task<Result<PlayerSearchChange>> RunAsync(PlayerSearchCriteria criteria, bool apply, CancellationToken cancellationToken = default);
}

// Runs the game's player search with the filters asked for, after checking each against the game's own options. The
// search screen is the user's own: a dry run reads what it holds, so the user knows what a run would replace.
public class PlayerSearchService(IPlayerSearchGameClient search, IScoutingGameClient scouting) : IPlayerSearchService
{
    /// <summary>
    /// Writing conditions to the game's filter editor has not been verified live: a first attempt (a Store without the
    /// editor panel open, then an Add with a hand-built record) crashed the game (#185). Until the sequence is checked
    /// against the game, a dry run validates and plans conditions but applying them is refused.
    /// </summary>
    public bool ConditionWritesVerified { get; init; }

    public async Task<Result<PlayerSearchChange>> RunAsync(
        PlayerSearchCriteria criteria, bool apply, CancellationToken cancellationToken = default)
    {
        try
        {
            var choices = search.GetChoicesAsync(cancellationToken);
            var before = search.GetFiltersAsync(cancellationToken);
            var names = criteria.Conditions.Count > 0 ? search.GetConditionNamesAsync(cancellationToken) : Task.FromResult(new List<string>());

            await Task.WhenAll(choices, before, names);

            var known = await choices;
            known.Conditions = await names;

            var errors = Check(criteria, known);

            if (errors.Count > 0)
            {
                return Result.Fail<PlayerSearchChange>(errors);
            }

            var change = new PlayerSearchChange { Applied = apply, Before = await before, Planned = criteria };
            var replaced = ReplacedConditions(criteria, change.Before);

            if (change.Before.ConditionsUnread)
            {
                change.Notes.Add("The game didn't answer the read of the filter's conditions in time, so they aren't listed.");
            }

            if (replaced is not null)
            {
                change.Notes.Add(replaced);
            }

            if (!apply)
            {
                return Result.Ok(change);
            }

            if ((criteria.Conditions.Count > 0 || criteria.KeepExistingConditions) && !ConditionWritesVerified)
            {
                return Result.Fail<PlayerSearchChange>(new ValidationError("conditions", [
                    "Setting filter-editor conditions (or asking to keep them) is not verified against the game yet (a first attempt crashed it), so applying it is " +
                    "refused. A dry run (apply=false) still validates and plans them; reading them back in the search's filters works."]));
            }

            await search.RunAsync(criteria, change.Before, cancellationToken);

            // Reading the results' count lets the search run to the end; its filters are read back after.
            var page = await scouting.GetPlayersAsync(
                ScoutingSource.Search, null, FocusPool.Recommended, [], false, false, 0, cancellationToken: cancellationToken);
            var after = page.Search ?? new PlayerSearchStatus();
            after.Filters = await search.GetFiltersAsync(cancellationToken);

            change.After = after;
            change.Total = page.Total;
            change.Notes.AddRange(Differences(criteria, change.Before, after.Filters));
            change.Steps = Steps(criteria, change.Before, after.Filters);
            return Result.Ok(change);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<PlayerSearchChange>(new GameUnavailableError(exception.Message));
        }
        catch (GameRejectedException exception)
        {
            return Result.Fail<PlayerSearchChange>(new ValidationError("game", [exception.Message]));
        }
    }

    private static List<IError> Check(PlayerSearchCriteria criteria, PlayerSearchChoices choices)
    {
        var errors = new List<IError>();

        void Add(string property, string message)
        {
            errors.Add(new ValidationError(property, [message]));
        }

        foreach (var (property, age) in new[] { ("minAge", criteria.MinAge), ("maxAge", criteria.MaxAge) })
        {
            if (age is { } value && !choices.Ages.Contains(value))
            {
                Add(property, $"The search's ages run {choices.Ages.FirstOrDefault()} to {choices.Ages.LastOrDefault()}.");
            }
        }

        if (criteria is { MinAge: { } from, MaxAge: { } to } && from > to)
        {
            Add("maxAge", "The age range ends before it starts.");
        }

        var unknown = criteria.Positions.Where(position => !choices.Positions.Contains(position)).ToList();

        if (unknown.Count > 0)
        {
            Add("positions", $"The search doesn't take {string.Join(", ", unknown)}. It takes: {string.Join(", ", choices.Positions)}.");
        }

        if (criteria.PositionFamiliarity is { } familiarity)
        {
            if (criteria.Positions.Count == 0)
            {
                Add("positionFamiliarity", "A familiarity goes with positions.");
            }
            else if (!choices.Familiarities.Contains(familiarity))
            {
                Add("positionFamiliarity", $"The search takes: {string.Join(", ", choices.Familiarities)}.");
            }
        }

        if (criteria.MinScoutingGrade is { } grade)
        {
            // As the game writes it: "b+" is "B+".
            var known = choices.Grades.FirstOrDefault(g => string.Equals(g, grade.Trim(), StringComparison.OrdinalIgnoreCase));

            if (known is null)
            {
                Add("minScoutingGrade", $"The scouts' grades are {string.Join(", ", choices.Grades)}.");
            }

            criteria.MinScoutingGrade = known ?? grade;
        }

        CheckConditions(criteria, choices, Add);

        if (criteria is { InterestType: SearchInterestType.NotConsidered, InterestLevel: not null })
        {
            Add("interestLevel", "A level only goes with an interest that's considered.");
        }

        return errors;
    }

    private static void CheckConditions(PlayerSearchCriteria criteria, PlayerSearchChoices choices, Action<string, string> add)
    {
        for (var i = 0; i < criteria.Conditions.Count; i++)
        {
            var condition = criteria.Conditions[i];
            var at = $"conditions[{i}]";
            var name = condition.Condition.Trim();
            var matches = choices.Conditions.Where(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase)).ToList();

            if (matches.Count == 0)
            {
                var near = choices.Conditions
                    .Where(c => name.Length > 0 && (c.Contains(name, StringComparison.OrdinalIgnoreCase)
                        || name.Contains(c, StringComparison.OrdinalIgnoreCase)))
                    .Distinct().Take(10).ToList();
                add($"{at}.condition", $"The filter editor has no condition '{name}'." +
                    (near.Count > 0 ? $" Close: {string.Join(", ", near)}." : " Use the name as the game's add-condition list shows it."));
            }
            else if (matches.Count > 1)
            {
                add($"{at}.condition", $"The game has more than one condition called '{name}'; it can't be told which is meant.");
            }
            else
            {
                condition.Condition = matches[0];
            }

            if (condition is { Min: null, Max: null } && condition.Values.Count == 0)
            {
                add(at, "A condition needs min, max or values.");
            }

            if (condition is { Min: { } min, Max: { } max } && min > max)
            {
                add(at, "The range ends before it starts.");
            }

            if (condition.Compare is SearchComparison.Between or SearchComparison.NotBetween && condition is not { Min: not null, Max: not null })
            {
                add(at, "Between and NotBetween need both min and max.");
            }

            if (condition.Values.Count > 0 && (condition.Min is not null || condition.Max is not null))
            {
                add(at, "A condition takes min/max or values, not both.");
            }
        }
    }

    // What the search holds that was added by hand. What a run does with them (the reset's effect on the editor's
    // conditions) hasn't been verified against the game, so no promise is made.
    private static string? ReplacedConditions(PlayerSearchCriteria criteria, PlayerSearchFilters before)
    {
        if (before.Conditions.Count == 0)
        {
            return null;
        }

        var held = string.Join("; ", before.Conditions.Select(Describe));
        return $"The search holds {before.Conditions.Count} conditions added by hand: {held}. " +
            "Whether a run keeps them hasn't been verified; check them in the game after the run.";
    }

    private static string Describe(SearchConditionState state)
    {
        var value = state.Value ?? string.Join("-", new[] { state.Min, state.Max }.Where(v => v is not null));
        return $"{state.Operator?.ToString() ?? "And"} {state.Name} {state.ComparisonText ?? state.Comparison?.ToString()} {value}".Trim();
    }

    private static int ExpectedConditions(PlayerSearchCriteria criteria, PlayerSearchFilters before)
    {
        return (criteria.KeepExistingConditions ? before.Conditions.Count : 0) + criteria.Conditions.SelectMany(c => c.Rows()).ToList().Count;
    }

    // Each row against the condition the game holds at its place: after the kept ones, in the order asked.
    private static List<SearchStep> Steps(PlayerSearchCriteria criteria, PlayerSearchFilters before, PlayerSearchFilters after)
    {
        var offset = criteria.KeepExistingConditions ? before.Conditions.Count : 0;
        var steps = new List<SearchStep>();

        foreach (var (row, index) in criteria.Conditions.SelectMany(c => c.Rows()).ToList().Select((row, index) => (row, index)))
        {
            var c = row.Condition;
            var description = $"{c.Condition} {Wanted(row)}".Trim();
            var held = offset + index < after.Conditions.Count ? after.Conditions[offset + index] : null;

            if (held is null)
            {
                steps.Add(new SearchStep { Description = description, Status = "Failed", Detail = "The game doesn't hold this condition." });
                continue;
            }

            var wrong = new List<string>();

            // The editor may name a condition longer than the add list does ("Divisão em que Joga" for "Divisão").
            if (held.Name is { } heldName && !heldName.Contains(c.Condition, StringComparison.OrdinalIgnoreCase))
            {
                wrong.Add($"condition {heldName}");
            }

            if (row.Value is not null && !string.Equals(held.Value, row.Value, StringComparison.OrdinalIgnoreCase))
            {
                wrong.Add($"value {held.Value ?? "none"}");
            }

            if (c.Min is { } min && held.Min != min.ToString(CultureInfo.InvariantCulture))
            {
                wrong.Add($"min {held.Min ?? "none"}");
            }

            if (c.Max is { } max && held.Max != max.ToString(CultureInfo.InvariantCulture))
            {
                wrong.Add($"max {held.Max ?? "none"}");
            }

            if (c.Compare is { } compare && held.Comparison != compare)
            {
                wrong.Add($"comparison {held.ComparisonText ?? held.Comparison?.ToString() ?? "none"}");
            }

            if (held.Operator != row.Operator)
            {
                wrong.Add($"operator {held.Operator?.ToString() ?? "none"}");
            }

            steps.Add(wrong.Count == 0
                ? new SearchStep { Description = description, Status = "Done" }
                : new SearchStep { Description = description, Status = "Failed", Detail = $"The game holds {string.Join(", ", wrong)}." });
        }

        return steps;
    }

    private static string Wanted(SearchConditionRow row)
    {
        var c = row.Condition;
        var parts = new List<string>();

        if (row.Value is not null)
        {
            parts.Add(row.Value);
        }

        if (c.Min is { } min)
        {
            parts.Add($"min {min}");
        }

        if (c.Max is { } max)
        {
            parts.Add($"max {max}");
        }

        return string.Join(" ", parts);
    }

    // What the game holds that differs from what was asked: it can quietly leave a step out.
    private static IEnumerable<string> Differences(PlayerSearchCriteria criteria, PlayerSearchFilters before, PlayerSearchFilters after)
    {
        if (!criteria.QuickFilters.ToHashSet().SetEquals(after.QuickFilters))
        {
            yield return $"The game's quick filters differ from those asked for: on {Listed(after.QuickFilters)}.";
        }

        var wanted = new HashSet<SearchRuleKind>();

        if (criteria.MinAge is not null || criteria.MaxAge is not null)
        {
            wanted.Add(SearchRuleKind.Age);
        }

        if (criteria.Positions.Count > 0)
        {
            wanted.Add(SearchRuleKind.Position);
        }

        if (criteria.MinScoutingGrade is not null)
        {
            wanted.Add(SearchRuleKind.ScoutingGrade);
        }

        var on = after.Rules.Select(rule => rule.Kind).ToList();

        if (!wanted.SetEquals(on))
        {
            yield return $"The game's rules differ from those asked for: on {Listed(on)}.";
        }

        var expected = ExpectedConditions(criteria, before);

        if (criteria.Conditions.Count > 0 && !after.ConditionsUnread && after.Conditions.Count != expected)
        {
            yield return $"The game holds {after.Conditions.Count} filter conditions; {expected} were expected.";
        }

        if (criteria.InterestType is { } type && after.InterestType != type)
        {
            yield return $"The game kept the interest at {after.InterestType}.";
        }

        if (criteria.InterestLevel is { } level && after.InterestLevel != level)
        {
            yield return $"The game kept the interest level at {after.InterestLevel}.";
        }
    }

    private static string Listed<T>(List<T> items)
    {
        return items.Count > 0 ? string.Join(", ", items) : "none";
    }
}
