namespace FootballManager.Domain.Players;

/// <summary>A first-team player as the Medical Centre sees him.</summary>
public class PlayerFitness
{
    public int? PlayerId { get; set; }
    public string? Name { get; set; }

    /// <summary>Condition in percent, and the game's word for it (in the game's language).</summary>
    public int? Condition { get; set; }

    public string? ConditionLabel { get; set; }

    /// <summary>Match sharpness in percent, and the game's word for it (in the game's language).</summary>
    public int? Sharpness { get; set; }

    public string? SharpnessLabel { get; set; }

    /// <summary>The game's fatigue number: the higher, the more tired. It runs below zero, so compare players.</summary>
    public int? Fatigue { get; set; }

    /// <summary>Recent matches and minutes, as the game words them (in the game's language).</summary>
    public string? MatchLoad { get; set; }

    /// <summary>The Medical Centre's overall injury risk number: the higher, the riskier.</summary>
    public int? InjuryRisk { get; set; }

    /// <summary>The main factor behind the risk, as the game words it (in the game's language, not a key).</summary>
    public string? InjuryRiskReason { get; set; }

    /// <summary>The Medical Centre's one-line assessment, as the game words it.</summary>
    public string? InjuryRiskNote { get; set; }

    /// <summary>The game's own injured flag. True with no <c>injury</c> means the details were not answered (see warnings).</summary>
    public bool? IsInjured { get; set; }

    /// <summary>The current injury; null when the player is fit.</summary>
    public PlayerInjury? Injury { get; set; }
}
