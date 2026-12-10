using System.Globalization;
using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Domain.Scouting;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Scouting;

namespace FootballManager.Infrastructure.Clients;

// The conditions of the player search's filter editor (minutes, division, value, ...), through the plugin as the editor
// works them: a condition is added from the add-condition list, which gives the filter a rule of its own; that rule is
// then set with the editor's events (comparison, minimum, maximum, value, operator), each sent to the rule by its place
// in the filter's rule list. Used inside a filter session (stored, then applied or put back) by PlayerSearchBridgeClient.
internal sealed class SearchConditionEditor(GameBridge bridge)
{
    private const int AddReads = 8;
    private static readonly TimeSpan AddPause = TimeSpan.FromMilliseconds(300);

    /// <summary>One rule of the filter as read: its place in the list, its game ids, and what it holds.</summary>
    internal sealed record Held(int Position, long Type, long Index, BridgeSearchRuleDto Rule);

    /// <summary>The options the editor's add-condition list offers, by name.</summary>
    public async Task<List<BridgeFilterItemDto>> OptionsAsync(CancellationToken cancellationToken)
    {
        var options = await bridge.GetRecordAsync<BridgeConditionOptionsDto>(
            OnFilter().Props([PlayerSearchConstants.PossibleConditions]), cancellationToken);

        return Leaves(options.Values.PossibleConditions);
    }

    /// <summary>Every rule of the filter's list: the standing ones that are on, and the conditions added in the editor.</summary>
    public async Task<List<Held>> ReadAsync(CancellationToken cancellationToken)
    {
        var list = await bridge.GetListAsync<BridgeSearchRuleDto>(
            BridgeQuery.FromHuman().Context(ScoutingConstants.SearchType, ScoutingConstants.PlayerSearch)
                .List(PlayerSearchConstants.CompareRules).WithHumanAndTeam().Props(PlayerSearchConstants.ConditionState),
            cancellationToken, gapsExpected: true);

        return list.Items.Select((item, position) => new Held(position, IdOf(item.Source, "Type"), IdOf(item.Source, "Index"), item.Values)).ToList();
    }

    /// <summary>The conditions added in the editor: the rules whose names aren't those of the standing rules.</summary>
    public static List<SearchConditionState> Conditions(IEnumerable<Held> held, IReadOnlySet<string> standingNames)
    {
        return held.Where(rule => rule.Rule.Name is { } name && !standingNames.Contains(name)).Select(State).ToList();
    }

    public static SearchConditionState State(Held held)
    {
        var rule = held.Rule;

        return new SearchConditionState
        {
            Name = rule.Name,
            Enabled = rule.Enabled == true,
            Comparison = Compare(rule.Comparison?.Id),
            ComparisonText = rule.Comparison?.Text,
            Min = rule.Comparison?.Id is PlayerSearchConstants.AtMost or PlayerSearchConstants.Is or PlayerSearchConstants.IsNot ? null : rule.MinValue?.Name,
            Max = rule.Comparison?.Id is PlayerSearchConstants.AtLeast or PlayerSearchConstants.Is or PlayerSearchConstants.IsNot ? null : rule.MaxValue?.Name,
            Value = rule.Comparison?.Id is PlayerSearchConstants.Is or PlayerSearchConstants.IsNot ? rule.Value?.Name : null,
            Operator = rule.And is { } and ? and ? SearchLogicalOperator.And : SearchLogicalOperator.Or : null
        };
    }

    /// <summary>Removes the given rules, last first so that the places of the others hold.</summary>
    public async Task RemoveAsync(IEnumerable<Held> rules, CancellationToken cancellationToken)
    {
        foreach (var rule in rules.OrderByDescending(r => r.Position))
        {
            await EventAsync(rule.Position, PlayerSearchConstants.RemoveConditionEvent, ("data", "null"), cancellationToken);
        }
    }

    /// <summary>Adds one condition row and sets it; throws <see cref="GameRejectedException"/> naming the row the game won't take.</summary>
    public async Task AddAsync(Row row, CancellationToken cancellationToken)
    {
        var option = (await OptionsAsync(cancellationToken)).FirstOrDefault(o => Same(o.Name, row.Condition) && (row.Type is null || o.Id == row.Type))
            ?? throw new GameRejectedException($"The game's add-condition list has no '{row.Condition}'.");

        var before = (await ReadAsync(cancellationToken)).Select(h => h.Index).ToHashSet();

        await bridge.WriteAsync<JsonElement>(
            OnSearch().ToWrite("/native", ("event", PlayerSearchConstants.AddConditionEvent), ("data", OptionJson(option)), ("template", "none")),
            cancellationToken);

        var added = await NewRuleAsync(before, row.Condition, cancellationToken);
        var options = (await bridge.GetRecordAsync<BridgeSearchRuleDto>(
            OnRule(added.Position).Props(PlayerSearchConstants.ConditionOptions), cancellationToken)).Values;

        await SetAsync(added, options, row, cancellationToken);
    }

    // A rule not there before: the add takes the game a few frames.
    private async Task<Held> NewRuleAsync(HashSet<long> before, string condition, CancellationToken cancellationToken)
    {
        for (var read = 0; read < AddReads; read++)
        {
            var added = (await ReadAsync(cancellationToken)).Where(h => !before.Contains(h.Index)).ToList();

            if (added.Count > 0)
            {
                return added[^1];
            }

            await Task.Delay(AddPause, cancellationToken);
        }

        throw new GameRejectedException($"The game didn't add the condition '{condition}'.");
    }

    private async Task SetAsync(Held added, BridgeSearchRuleDto options, Row row, CancellationToken cancellationToken)
    {
        var flag = Flag(row, options, added);

        if (flag != added.Rule.Comparison?.Id)
        {
            await EventAsync(added.Position, PlayerSearchConstants.ComparisonEvent, ("field", $"Data:{Unsigned(flag)}"), cancellationToken);
        }

        if (row.Min is { } min)
        {
            await PickAsync(added, PlayerSearchConstants.MinValueEvent, PlayerSearchConstants.MinValues, options.MinValues, row, min, cancellationToken);
        }

        if (row.Max is { } max)
        {
            await PickAsync(added, PlayerSearchConstants.MaxValueEvent, PlayerSearchConstants.MaxValues, options.MaxValues, row, max, cancellationToken);
        }

        if (row.Value is { } value)
        {
            var item = Leaves(options.Values ?? []).FirstOrDefault(i => Same(i.Name, value))
                ?? throw new GameRejectedException(
                    $"'{row.Condition}' has no value '{value}'. It takes: {Listed(Leaves(options.Values ?? []), value)}.");

            // A flat list's item is sent as the game holds it; one inside groups, as its name and id.
            await PickItemAsync(added, PlayerSearchConstants.ValueEvent, PlayerSearchConstants.Values, options.Values, item, cancellationToken);
        }

        // A new condition joins with And; the toggle flips it.
        if ((row.Operator == SearchLogicalOperator.And) != (added.Rule.And ?? true))
        {
            await EventAsync(added.Position, PlayerSearchConstants.OperatorEvent, ("data", "null"), cancellationToken);
        }
    }

    private async Task PickAsync(
        Held added, string pickEvent, string list, List<BridgeFilterItemDto>? items, Row row, int number, CancellationToken cancellationToken)
    {
        var item = Leaves(items ?? []).FirstOrDefault(i => i.Name == number.ToString(CultureInfo.InvariantCulture))
            ?? throw new GameRejectedException($"'{row.Condition}' can't be {number}. It takes: {Listed(Leaves(items ?? []), null)}.");

        await PickItemAsync(added, pickEvent, list, items, item, cancellationToken);
    }

    private Task PickItemAsync(
        Held added, string pickEvent, string list, List<BridgeFilterItemDto>? items, BridgeFilterItemDto item, CancellationToken cancellationToken)
    {
        var flat = items?.All(i => i.ChildList is null) == true;

        return flat
            ? EventAsync(added.Position, pickEvent, ("field", $"Data:@{list}[ID={Number(item.Id)}]"), cancellationToken)
            : EventAsync(added.Position, pickEvent,
                ("data", JsonSerializer.Serialize(new Dictionary<string, object?> { ["Name"] = item.Name, ["ID"] = (long)item.Id!.Value })), cancellationToken);
    }

    // The comparison asked for, else the one the values call for; it must be one the condition offers.
    private static uint Flag(Row row, BridgeSearchRuleDto options, Held added)
    {
        var wanted = row.Compare switch
        {
            SearchComparison.AtLeast => PlayerSearchConstants.AtLeast,
            SearchComparison.AtMost => PlayerSearchConstants.AtMost,
            SearchComparison.Between => PlayerSearchConstants.Between,
            SearchComparison.NotBetween => PlayerSearchConstants.NotBetween,
            SearchComparison.Is => PlayerSearchConstants.Is,
            SearchComparison.IsNot => PlayerSearchConstants.IsNot,
            _ when row.Value is not null => PlayerSearchConstants.Is,
            _ when row is { Min: not null, Max: not null } => PlayerSearchConstants.Between,
            _ when row.Max is not null => PlayerSearchConstants.AtMost,
            _ => PlayerSearchConstants.AtLeast
        };
        var offered = (options.Comparisons ?? []).Where(c => c.Id is not null).Select(c => (uint)c.Id!.Value).ToList();

        if (offered.Count > 0 && !offered.Contains(wanted))
        {
            var names = string.Join(", ", (options.Comparisons ?? []).Select(c => c.Text));
            throw new GameRejectedException($"'{row.Condition}' can't be compared that way. It takes: {names}.");
        }

        return wanted;
    }

    private Task EventAsync(int position, string ruleEvent, (string Name, string Value) data, CancellationToken cancellationToken)
    {
        return bridge.WriteAsync<JsonElement>(OnRule(position).ToWrite("/native", ("event", ruleEvent), data, ("template", "none")), cancellationToken);
    }

    private static BridgeQuery OnSearch()
    {
        return ScoutingBridgeClient.InSearch(BridgeQuery.FromHuman(), ScoutingConstants.PlayerSearch)
            .Base(PlayerSearchConstants.Search).WithHumanAndTeam();
    }

    private static BridgeQuery OnFilter()
    {
        return ScoutingBridgeClient.InSearch(BridgeQuery.FromHuman(), ScoutingConstants.PlayerSearch)
            .Base(PlayerSearchConstants.Filter).WithHumanAndTeam();
    }

    // A rule of the list by its place: a selector in the path, so no hold (the rule is read, not kept bound).
    private static BridgeQuery OnRule(int position)
    {
        return ScoutingBridgeClient.InSearch(BridgeQuery.FromHuman(), ScoutingConstants.PlayerSearch)
            .Base($"{PlayerSearchConstants.CompareRules}[{position.ToString(CultureInfo.InvariantCulture)}]").WithHumanAndTeam();
    }

    // The option as the game's own add event carries it: its name and id, and its record (text and id).
    private static string OptionJson(BridgeFilterItemDto option)
    {
        var record = new Dictionary<string, object?> { ["Name"] = option.Name, ["ID"] = (long)option.Id!.Value };

        if (option.PropertyValue is { ValueKind: JsonValueKind.Object } property)
        {
            record["PropertyValue"] = new Dictionary<string, object?>
            {
                ["Text"] = property.TryGetProperty("Text", out var text) ? text.GetString() : option.Name,
                ["ID"] = property.TryGetProperty("ID", out var id) && id.TryGetInt64(out var number) ? number : null
            };
        }

        return JsonSerializer.Serialize(record);
    }

    // The values that can be picked: an entry with a ChildList only groups the ones below.
    internal static List<BridgeFilterItemDto> Leaves(IEnumerable<BridgeFilterItemDto> items)
    {
        return items.SelectMany(item => item.ChildList is { } children ? Leaves(children) : item.Name is null ? [] : [item]).ToList();
    }

    private static string Listed(List<BridgeFilterItemDto> items, string? like)
    {
        var names = items.Select(i => i.Name!).Where(n => like is null || n.Contains(like[..Math.Min(3, like.Length)], StringComparison.OrdinalIgnoreCase));
        return string.Join(", ", names.Take(30));
    }

    private static bool Same(string? a, string? b)
    {
        return string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static SearchComparison? Compare(long? flag)
    {
        return flag switch
        {
            PlayerSearchConstants.AtLeast => SearchComparison.AtLeast,
            PlayerSearchConstants.AtMost => SearchComparison.AtMost,
            PlayerSearchConstants.Between => SearchComparison.Between,
            PlayerSearchConstants.NotBetween => SearchComparison.NotBetween,
            PlayerSearchConstants.Is => SearchComparison.Is,
            PlayerSearchConstants.IsNot => SearchComparison.IsNot,
            _ => null
        };
    }

    private static long IdOf(BridgeReferenceDto? source, string id)
    {
        return source?.Ids is { } ids && ids.TryGetValue(id, out var value) && value.TryGetInt64(out var number) ? number : -1;
    }

    private static string Number(decimal? id) => ((long)id!.Value).ToString(CultureInfo.InvariantCulture);

    private static string Unsigned(uint value) => $"u:{value.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>A condition row to add: one condition with one set of values, as the editor holds a row.</summary>
    internal sealed record Row(
        string Condition, long? Type, int? Min, int? Max, string? Value, SearchComparison? Compare, SearchLogicalOperator Operator);
}
