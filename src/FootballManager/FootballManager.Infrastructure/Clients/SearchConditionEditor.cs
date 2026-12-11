using System.Globalization;
using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Domain.Scouting;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Scouting;

namespace FootballManager.Infrastructure.Clients;

// The conditions of the player search's filter editor (minutos, divisao, valor, ...): READ side only. Writing them
// (adding a condition from the add-condition list, setting its comparison, minimum, maximum, value and operator) is
// not here: a first attempt crashed the game (#185), and it has to be rewritten with the game's own records, in the
// recorded sequence with the editor panel open, and checked live before it comes back.
internal sealed class SearchConditionEditor(GameBridge bridge)
{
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

        // A rule whose properties the game left pending or refused would read as missing or disabled: an incomplete read
        // isn't taken for the filter's state.
        if (list.Items.Any(item => item.Pending is { Count: > 0 } || item.Errors is { Count: > 0 }))
        {
            throw new GameUnavailableException("The game didn't answer every property of the filter's conditions.");
        }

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

    private static BridgeQuery OnFilter()
    {
        return ScoutingBridgeClient.InSearch(BridgeQuery.FromHuman(), ScoutingConstants.PlayerSearch)
            .Base(PlayerSearchConstants.Filter).WithHumanAndTeam();
    }

    // The values that can be picked: an entry with a ChildList only groups the ones below.
    internal static List<BridgeFilterItemDto> Leaves(IEnumerable<BridgeFilterItemDto> items)
    {
        return items.SelectMany(item => item.ChildList is { } children ? Leaves(children) : item.Name is null ? [] : [item]).ToList();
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
}
