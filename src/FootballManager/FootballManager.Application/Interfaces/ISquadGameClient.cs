using FootballManager.Domain.Players;

namespace FootballManager.Application.Interfaces;

/// <summary>The club's players on loan elsewhere, with what the read had to say about them (Warnings is never null; empty means none).</summary>
public record LoanedOut(List<Player> Players, List<string> Warnings);

/// <summary>Reads the squad from the running game. Throws <see cref="Exceptions.GameUnavailableException"/> when it can't.</summary>
public interface ISquadGameClient
{
    /// <summary>
    /// Returns the user's first-team squad with the given <paramref name="attributes"/> for each player, plus current
    /// and potential ability when <paramref name="includeAbility"/> is set and this season's numbers when
    /// <paramref name="includeStats"/> is and the <paramref name="statGroups"/> asked for.
    /// <paramref name="includeContracts"/> adds each player's contract and transfer situation.
    /// Only what is asked for is fetched.
    /// </summary>
    Task<Squad> GetSquadAsync(
        IReadOnlyCollection<AttributeDefinition> attributes,
        bool includeAbility,
        bool includeStats,
        IReadOnlyCollection<PlayerStatGroup> statGroups,
        bool includeContracts = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Another squad of the club (a team of <see cref="GetClubTeamsAsync"/>'s, not the first team) read like <see cref="GetSquadAsync"/>,
    /// with the same fields; the team is already chosen and is not looked up again. <paramref name="clubTeams"/> are all the club's squads: each
    /// player is marked with the others he is also in. The user's own team is put back after. A squad with no players is an empty answer.
    /// </summary>
    Task<Squad> GetClubSquadAsync(
        ClubTeam team,
        IReadOnlyCollection<ClubTeam> clubTeams,
        IReadOnlyCollection<AttributeDefinition> attributes,
        bool includeAbility,
        bool includeStats,
        IReadOnlyCollection<PlayerStatGroup> statGroups,
        bool includeContracts = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The squads the user's club has: its first team and each reserve or youth team the game keeps for it, each with its id, name,
    /// division and number of players. Read only; the game's current team isn't changed.
    /// </summary>
    Task<ClubTeams> GetClubTeamsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds to a squad <see cref="GetSquadAsync"/> returned the parts that cost reads of their own: the squad registration per
    /// competition and each player's registration status, and each player's suspensions and cards. Nothing is read when
    /// <paramref name="extras"/> asks for none.
    /// </summary>
    Task AddExtrasAsync(Squad squad, SquadExtras extras, CancellationToken cancellationToken = default);

    /// <summary>
    /// The players the user's club owns who are on loan at other clubs (the game's squad list leaves them out), read like
    /// <see cref="GetSquadAsync"/>, each with the club he is on loan at (the game's LoanClub) and the loan's end date.
    /// </summary>
    Task<LoanedOut> GetLoanedOutAsync(
        IReadOnlyCollection<AttributeDefinition> attributes,
        bool includeAbility,
        bool includeStats,
        IReadOnlyCollection<PlayerStatGroup> statGroups,
        bool includeContracts = false,
        CancellationToken cancellationToken = default);
}
