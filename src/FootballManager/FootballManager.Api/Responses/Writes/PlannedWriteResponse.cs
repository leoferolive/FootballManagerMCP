using System.Text.Json.Serialization;

namespace FootballManager.Api.Responses.Writes;

/// <summary>What a write's dry run adds to its answer: the token that applies exactly this plan.</summary>
public abstract class PlannedWriteResponse
{
    /// <summary>
    /// Dry runs only: pass it as planToken with apply=true to write this plan. It covers the request shown and the
    /// game's state now, is used once and expires (see planTokenExpiresAt). Left out when there's nothing to apply.
    /// </summary>
    [JsonPropertyOrder(1000)]
    public string? PlanToken { get; set; }

    /// <summary>When the planToken stops being accepted (UTC).</summary>
    [JsonPropertyOrder(1001)]
    public DateTimeOffset? PlanTokenExpiresAt { get; set; }
}
