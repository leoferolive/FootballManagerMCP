namespace FootballManager.Api.Responses.Players;

/// <summary>A player's squad status, in the game's language; only with includeContracts. A part the game doesn't set is left out.</summary>
public class SquadStatusResponse
{
    /// <summary>The playing time his contract agrees.</summary>
    public string? Agreed { get; set; }

    /// <summary>The playing time agreed for a later season, when the contract sets one.</summary>
    public string? Future { get; set; }

    /// <summary>The playing time he is getting.</summary>
    public string? Actual { get; set; }

    /// <summary>The game's verdict on the two, e.g. "Matches promised playing time".</summary>
    public string? ComparedWithAgreed { get; set; }
}
