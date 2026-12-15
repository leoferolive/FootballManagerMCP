namespace FootballManager.Domain.Teams;

/// <summary>A count under the game's display label (its text, in its language: never a key).</summary>
public class LabelledCount
{
    public string Label { get; set; } = string.Empty;
    public int Value { get; set; }
}
