namespace FootballManager.Domain.Transfers;

/// <summary>A bonus or clause of a player's contract, as the contract screen lists it: the game's text, in its language.</summary>
public class ContractAddOn
{
    /// <summary>E.g. "Bónus por Presença", "Cláusula de Rescisão (Clubes Estrangeiros)".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The amount or value as the game writes it, in the user's currency (e.g. "165m R$"); null when it has none.</summary>
    public string? Value { get; set; }

    /// <summary>The game's detail line, e.g. "30.000 R$ após 10 assistências para o campeonato na época em curso".</summary>
    public string? Info { get; set; }

    /// <summary>True when the game shows it disabled (no longer applies); null otherwise.</summary>
    public bool? Disabled { get; set; }
}
