namespace FootballManager.Application.Interfaces;

/// <summary>The optional parts of get_squad that cost reads of their own: each is off unless asked for.</summary>
public record SquadExtras(bool Registration = false, bool Discipline = false)
{
    public bool Any => Registration || Discipline;
}
