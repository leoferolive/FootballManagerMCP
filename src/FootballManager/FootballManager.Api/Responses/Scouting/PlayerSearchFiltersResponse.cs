using FootballManager.Domain.Scouting;

namespace FootballManager.Api.Responses.Scouting;

/// <summary>What the game's player search filters on.</summary>
public class PlayerSearchFiltersResponse
{
    public List<SearchQuickFilter> QuickFilters { get; set; } = [];
    public SearchInterestType? InterestType { get; set; }
    public SearchInterestLevel? InterestLevel { get; set; }

    /// <summary>The standing rules switched on, with the game's labels.</summary>
    public List<SearchRuleResponse> Rules { get; set; } = [];

    /// <summary>The conditions added in the game's filter editor (minutes, division, ...), in its order.</summary>
    public List<SearchConditionState>? Conditions { get; set; }

    /// <summary>True when the game didn't answer the read of the conditions in time.</summary>
    public bool? ConditionsUnread { get; set; }

    /// <summary>Conditions the game counts beyond these, not read one by one.</summary>
    public int? OtherConditions { get; set; }
}
