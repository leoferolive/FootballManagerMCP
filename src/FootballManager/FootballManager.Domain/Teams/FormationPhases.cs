namespace FootballManager.Domain.Teams;

/// <summary>Shapes in possession (chances are the team's chances for) and out of possession (its chances against).</summary>
public class FormationPhases
{
    public List<FormationUsage> InPossession { get; set; } = [];
    public List<FormationUsage> OutOfPossession { get; set; } = [];
}
