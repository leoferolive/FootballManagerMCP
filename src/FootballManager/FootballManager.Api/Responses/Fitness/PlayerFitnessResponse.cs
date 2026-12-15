using FootballManager.Api.Responses.Players;

namespace FootballManager.Api.Responses.Fitness;

public class PlayerFitnessResponse
{
    public int? PlayerId { get; set; }
    public string? Name { get; set; }

    /// <summary>Condition in percent; null when the game gives none (an injured player), see <see cref="ConditionLabel"/>.</summary>
    public int? Condition { get; set; }

    /// <summary>The game's word for the condition, in its language: not a key.</summary>
    public string? ConditionLabel { get; set; }

    public int? Sharpness { get; set; }
    public string? SharpnessLabel { get; set; }

    /// <summary>The game's fatigue number: the higher, the more tired; it runs below zero.</summary>
    public int? Fatigue { get; set; }

    /// <summary>Recent matches and minutes, in the game's words.</summary>
    public string? MatchLoad { get; set; }

    /// <summary>The overall injury risk number the list is sorted by (higher is riskier).</summary>
    public int? InjuryRisk { get; set; }

    /// <summary>The main factor behind the risk, in the game's words: not a stable key.</summary>
    public string? InjuryRiskReason { get; set; }

    public string? InjuryRiskNote { get; set; }

    /// <summary>The game's injured flag. True with no injury block means the details came unanswered (see warnings), not that he is fit.</summary>
    public bool? IsInjured { get; set; }

    /// <summary>The current injury; left out when the player is fit.</summary>
    public PlayerInjuryResponse? Injury { get; set; }
}
