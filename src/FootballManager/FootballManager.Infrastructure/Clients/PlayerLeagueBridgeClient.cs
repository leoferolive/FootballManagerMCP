using FootballManager.Application.Interfaces;
using FootballManager.Domain.Teams;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Teams;

namespace FootballManager.Infrastructure.Clients;

// A player's league, for ranking him against it: he is found where the scouting client finds players (his club's squad,
// a scouting list, a competition's stats, the game's search), then his club's division and its team list are read
// under him (person.Club.MainTeam.Division.TeamList), and those teams are made known to the teams client with that place.
internal sealed class PlayerLeagueBridgeClient(GameBridge bridge, IPlayerPlaces players, TeamsBridgeClient teams) : IPlayerLeagueGameClient
{
    public async Task<CompetitionTeams?> GetLeagueOfPlayerAsync(int playerId, CancellationToken cancellationToken = default)
    {
        var places = await players.PlacesOfAsync([playerId], cancellationToken);

        if (!places.TryGetValue(playerId, out var place))
        {
            return null;
        }

        var divisionPath = $"{place.Path}.{TeamConstants.PersonDivision}";
        var root = place.Root == GameConstants.GameRoot ? BridgeQuery.FromGame().WithHumanAndTeam() : BridgeQuery.FromHuman();

        var division = await bridge.GetRecordAsync<BridgeTeamDto>(
            place.On(root).Base(divisionPath).Props([GameConstants.UniqueId, GameConstants.Name]), cancellationToken);

        // A free agent has no club, a club no division: the game answers with nothing in them.
        if (division.Values is not { Id: { } divisionId, Name: { } divisionName })
        {
            return null;
        }

        var listPath = $"{divisionPath}.{TeamConstants.TeamList}";
        var list = await bridge.GetListAsync<BridgeTeamDto>(
            place.On(root).FixtureWindow().List(listPath).Props([GameConstants.UniqueId, GameConstants.Name]),
            cancellationToken,
            gapsExpected: true);

        var identity = await ListIdentity.RequireNamedAsync(
            bridge, list.Items, $"teams of {divisionName}", tolerateSome: true, GameConstants.Name,
            team => team.Name, (team, name) => team.Name = name, team => team.Id, "team", cancellationToken);

        ListIdentity.Log(bridge, identity, "team");

        var rows = list.Items.Select(item => (item.Values.Id, item.Values.Name)).ToList();
        teams.Learn(place, listPath, rows);

        return new CompetitionTeams(
            divisionName,
            rows.Where(row => row.Id is not null && row.Name is not null).Select(row => new KnownTeam(row.Id!.Value, row.Name!, divisionName)).DistinctBy(t => t.Id).ToList(),
            divisionId,
            ListIdentity.Warnings(identity, "team") is { Count: > 0 } dropped ? dropped : null);
    }
}
