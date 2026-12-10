using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Promises;

/// <summary>One promise of the manager's lists, keyed by the game's property paths.</summary>
internal sealed class BridgePromiseDto
{
    [JsonPropertyName(PromiseConstants.RecipientId)]
    public int? RecipientId { get; set; }

    [JsonPropertyName(PromiseConstants.RecipientName)]
    public string? RecipientName { get; set; }

    [JsonPropertyName(PromiseConstants.RecipientIsPlayer)]
    public bool? RecipientIsPlayer { get; set; }

    [JsonPropertyName(PromiseConstants.Title)]
    public string? Title { get; set; }

    [JsonPropertyName(PromiseConstants.Description)]
    public string? Description { get; set; }

    [JsonPropertyName(PromiseConstants.StartDate)]
    public string? StartDate { get; set; }

    [JsonPropertyName(PromiseConstants.EndDate)]
    public string? EndDate { get; set; }

    [JsonPropertyName(PromiseConstants.DaysRemaining)]
    public int? DaysRemaining { get; set; }

    [JsonPropertyName(PromiseConstants.TimePassedPercent)]
    public double? TimePassedPercent { get; set; }

    [JsonPropertyName(PromiseConstants.TimeLeft)]
    public string? TimeLeft { get; set; }

    [JsonPropertyName(PromiseConstants.Status)]
    public string? Status { get; set; }

    [JsonPropertyName(PromiseConstants.ProgressFlag)]
    public int? ProgressFlag { get; set; }

    [JsonPropertyName(PromiseConstants.StatusIcon)]
    public int? StatusIcon { get; set; }

    [JsonPropertyName(PromiseConstants.HasTarget)]
    public bool? HasTarget { get; set; }

    [JsonPropertyName(PromiseConstants.TargetTitle)]
    public string? TargetTitle { get; set; }

    [JsonPropertyName(PromiseConstants.TargetProgress)]
    public string? TargetProgress { get; set; }

    [JsonPropertyName(PromiseConstants.TargetCurrent)]
    public double? TargetCurrent { get; set; }

    [JsonPropertyName(PromiseConstants.TargetGoal)]
    public double? TargetGoal { get; set; }
}

/// <summary>One happiness area record: the level and the game's sentence.</summary>
internal sealed class BridgeHappinessAreaDto
{
    public int? Severity { get; set; }
    public string? Description { get; set; }
}

/// <summary>One thing a player is unhappy about.</summary>
internal sealed class BridgeHappinessReasonDto
{
    public string? Name { get; set; }
}

/// <summary>One squad player's happiness, keyed by the game's property paths.</summary>
internal sealed class BridgePlayerHappinessDto
{
    [JsonPropertyName(GameConstants.UniqueId)]
    public int? Id { get; set; }

    [JsonPropertyName(GameConstants.Name)]
    public string? Name { get; set; }

    [JsonPropertyName(PromiseConstants.Negatives)]
    public List<BridgeHappinessReasonDto>? Negatives { get; set; }

    [JsonPropertyName(PromiseConstants.PlayingTime)]
    public BridgeHappinessAreaDto? PlayingTime { get; set; }

    [JsonPropertyName(PromiseConstants.Club)]
    public BridgeHappinessAreaDto? Club { get; set; }

    [JsonPropertyName(PromiseConstants.Management)]
    public BridgeHappinessAreaDto? Management { get; set; }

    [JsonPropertyName(PromiseConstants.Treatment)]
    public BridgeHappinessAreaDto? Treatment { get; set; }
}
