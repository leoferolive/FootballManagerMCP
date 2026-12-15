namespace FootballManager.Domain.Competitions;

/// <summary>A competition's teams as read squad by squad, with what the game left unanswered.</summary>
public class CompetitionSquads
{
    public List<CompetitionSquad> Teams { get; set; } = [];

    /// <summary>Teams the game listed without an id or a name, which can't be read or told apart: not in <see cref="Teams"/>.</summary>
    public int TeamsLeftOut { get; set; }
}
