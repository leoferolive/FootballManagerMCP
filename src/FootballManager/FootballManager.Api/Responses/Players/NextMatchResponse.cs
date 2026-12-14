namespace FootballManager.Api.Responses.Players;

/// <summary>
/// Whether a player can play the club's next match, derived from the statuses and fields already read for him (no extra
/// read). available is false when a reason blocks him, null when the data can't tell (a status key we don't know), and
/// true only when nothing blocks him and every status is a known harmless one. Suspended and ineligible (a non-zero
/// IneligibilityReason on the team's status row) were seen live; not-registered and international duty were not (see the README).
/// </summary>
public class NextMatchResponse
{
    // Written even when null: the unknown state must stay visible (the host omits other nulls).
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.Never)]
    public bool? Available { get; set; }

    /// <summary>What keeps him out; left out when none.</summary>
    public List<NextMatchReasonResponse>? Reasons { get; set; }

    /// <summary>Things that don't stop him playing (fitness test, low match sharpness, needs a rest); left out when none.</summary>
    public List<NextMatchReasonResponse>? Warnings { get; set; }

    /// <summary>Why available is null: the status keys that could not be classified; left out otherwise.</summary>
    public string? Note { get; set; }
}

public class NextMatchReasonResponse
{
    /// <summary>Stable key: Injured, Suspended, NotRegistered, Ineligible, InternationalDuty, OnLoan; warnings: FitnessTest, NeedsRest, LowMatchSharpness, OnAYellowCard, Tired, ...</summary>
    public required string Key { get; set; }

    public string? Label { get; set; }
    public string? Detail { get; set; }
}
