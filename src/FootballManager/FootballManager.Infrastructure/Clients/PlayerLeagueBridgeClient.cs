using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Teams;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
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

        BridgeRecordDto<BridgeTeamDto> division;

        try
        {
            division = await bridge.GetRecordAsync<BridgeTeamDto>(
                place.On(root).Base(divisionPath).Props([GameConstants.UniqueId, GameConstants.Name]), cancellationToken);
        }
        catch (GameUnavailableException exception) when (exception.Message.Contains("(400)", StringComparison.Ordinal))
        {
            // The game found him a moment ago and now has no such item: the list moved on (recommendations are renewed).
            throw new PlayerNotLocatedException(
                $"he is no longer {Where(place)}: the game's list changed since it listed him. Look him up again and retry ({exception.Message})", exception);
        }

        // A free agent has no club, a club no division: the game answers with nothing in them.
        if (division.Values is not { Id: { } divisionId, Name: { } divisionName })
        {
            throw new PlayerNotLocatedException("he has no club, or his club has no division, so he has no league to be ranked against.");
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

    private static string Where(PlayerPlace place)
    {
        return place.Path.StartsWith(ScoutingConstants.Recommendations, StringComparison.Ordinal) ? "in the recommendations"
            : place.Path.StartsWith(ScoutingConstants.PersonSearch, StringComparison.Ordinal) ? "in the player search"
            : "where the game listed him";
    }
}
