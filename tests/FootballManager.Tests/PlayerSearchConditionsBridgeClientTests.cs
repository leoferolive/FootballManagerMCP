using FootballManager.Domain.Scouting;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// The read side of the filter editor's conditions, against answers shaped like the game's (ids and names anonymized):
// the rules list holds the standing Age rule and the conditions the user added; the add-condition list is a tree.
public class PlayerSearchConditionsBridgeClientTests
{
    private const string Rules = """
        {"count":4,"items":[
          {"source":{"$ref":"FilterCompareRule","ids":{"Type":11,"Index":1}},"values":{"Name":"Idade","Enabled":true,
            "SelectedCompareFlag":{"Text":"No Máximo","ID":8},"MinValue":{"Name":"15","ID":15},"MaxValue":{"Name":"29","ID":29},"LogicalOperatorSelection":true}},
          {"source":{"$ref":"FilterCompareRule","ids":{"Type":11,"Index":6}},"values":{"Name":"Minutos","Enabled":true,
            "SelectedCompareFlag":{"Text":"Pelo Menos","ID":4},"MinValue":{"Name":"2000","ID":2000},"MaxValue":{"Name":"5000","ID":5000},"LogicalOperatorSelection":true}},
          {"source":{"$ref":"FilterCompareRule","ids":{"Type":22,"Index":7}},"values":{"Name":"Divisão em que Joga","Enabled":true,
            "SelectedCompareFlag":{"Text":"É","ID":1},"FilterValue":{"Name":"League C","ID":3},"LogicalOperatorSelection":true}},
          {"source":{"$ref":"FilterCompareRule","ids":{"Type":22,"Index":8}},"values":{"Name":"Divisão em que Joga","Enabled":true,
            "SelectedCompareFlag":{"Text":"É","ID":1},"FilterValue":{"Name":"League B","ID":2},"LogicalOperatorSelection":false}}]}
        """;

    private const string Options = """
        {"source":{"$ref":"PersonFilter"},"values":{"PossibleConditions":[
          {"Name":"Nationality","ID":5,"PropertyValue":{"Text":"Nationality","ID":50}},
          {"RowData":{"Name":"Club","ID":null,"PropertyValue":0},"ChildList":[{"Name":"Division","ID":22,"PropertyValue":{"Text":"Division","ID":220}}]},
          {"RowData":{"Name":"General","ID":null,"PropertyValue":0},"ChildList":[{"RowData":{"Name":"Data","ID":null,"PropertyValue":0},
            "ChildList":[{"Name":"Minutes","ID":11,"PropertyValue":{"Text":"Minutes","ID":110}}]}]}]}}
        """;

    private readonly PlayerSearchBridgeClient _client;
    private readonly RouteHandler _plugin;
    private bool _rulesTimeOut;
    private bool _rulesPending;

    public PlayerSearchConditionsBridgeClientTests()
    {
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
        _plugin = new RouteHandler(path =>
        {
            var url = Uri.UnescapeDataString(path);
            return url switch
            {
                _ when url.Contains("CompareRules", StringComparison.Ordinal) =>
                    _rulesPending ? Rules.Replace("\"values\":{\"Name\":\"Minutos\"", "\"pending\":[\"Name\"],\"values\":{\"Name\":\"Minutos\"") : Rules,
                _ when url.Contains("PossibleConditions", StringComparison.Ordinal) => Options,
                _ when url.Contains("MinItems", StringComparison.Ordinal) => """{"source":{"$ref":"R"},"values":{"MinItems":[{"Name":"0","ID":0},{"Name":"18","ID":18}]}}""",
                _ when url.Contains("EditFilterString", StringComparison.Ordinal) => """{"source":{"$ref":"S"},"values":{"EditFilterString":"Edit (4)"}}""",
                _ when url.Contains("FilterRuleAge", StringComparison.Ordinal) =>
                    """{"source":{"$ref":"R"},"values":{"Enabled":true,"Name":"Idade"}}""",
                _ when url.Contains("FilterRule", StringComparison.Ordinal) =>
                    """{"source":{"$ref":"R"},"values":{"Enabled":false,"Name":"Other"}}""",
                _ => """{"source":{"$ref":"S"},"values":{}}"""
            };
        }, path => _rulesTimeOut && Uri.UnescapeDataString(path).Contains("CompareRules", StringComparison.Ordinal)
            ? System.Net.HttpStatusCode.InternalServerError
            : System.Net.HttpStatusCode.OK);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_plugin) { BaseAddress = new Uri("http://localhost:5121") });
        _client = new PlayerSearchBridgeClient(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));
    }

    [Fact]
    public async Task The_conditions_the_user_added_are_read_without_the_standing_rules_and_with_their_operators()
    {
        var filters = await _client.GetFiltersAsync();

        Assert.Equal(["Minutos", "Divisão em que Joga", "Divisão em que Joga"], filters.Conditions.Select(c => c.Name));
        var minutes = filters.Conditions[0];
        Assert.Equal(SearchComparison.AtLeast, minutes.Comparison);
        Assert.Equal("2000", minutes.Min);
        Assert.Equal(SearchLogicalOperator.And, minutes.Operator);
        Assert.Equal(["League C", "League B"], filters.Conditions.Skip(1).Select(c => c.Value));
        Assert.Equal(SearchLogicalOperator.Or, filters.Conditions[2].Operator);
        Assert.Null(filters.OtherConditions);
    }

    [Fact]
    public async Task The_add_condition_list_is_flattened_to_the_conditions_the_editor_can_add()
    {
        Assert.Equal(["Nationality", "Division", "Minutes"], await _client.GetConditionNamesAsync());
    }

    [Fact]
    public async Task A_filters_read_still_succeeds_when_the_conditions_read_fails_and_says_so()
    {
        _rulesTimeOut = true;

        var filters = await _client.GetFiltersAsync();

        Assert.True(filters.ConditionsUnread);
        Assert.Empty(filters.Conditions);
        // "Edit (4)" less the one standing rule that is on: the game's count is kept when the conditions can't be read.
        Assert.Equal(3, filters.OtherConditions);
    }

    [Fact]
    public async Task Applying_conditions_sends_nothing_to_the_game_for_them()
    {
        var criteria = new PlayerSearchCriteria { Conditions = [new SearchCondition { Condition = "Minutes", Min = 1000 }] };

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameRejectedException>(
            () => _client.RunAsync(criteria, new PlayerSearchFilters()));
        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameRejectedException>(
            () => _client.RunAsync(new PlayerSearchCriteria { KeepExistingConditions = true }, new PlayerSearchFilters()));

        Assert.DoesNotContain(_plugin.Paths, path => path.StartsWith("/native", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_conditions_read_with_properties_the_game_left_pending_is_not_taken_for_the_filters_state()
    {
        _rulesPending = true;

        var filters = await _client.GetFiltersAsync();

        Assert.True(filters.ConditionsUnread);
        Assert.Empty(filters.Conditions);
    }
}
