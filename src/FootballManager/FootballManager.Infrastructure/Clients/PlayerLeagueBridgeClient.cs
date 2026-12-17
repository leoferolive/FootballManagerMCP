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
    private const string PlainReadError = "The game couldn't answer (";

    // The game's plain read errors: its 400 (nothing there to read, or a query it didn't understand) or a 5xx it didn't explain as busy.
    private static bool IsPlainReadError(GameUnavailableException exception) =>
        exception is GameItemNotFoundException or GameQueryNotUnderstoodException || exception.Message.StartsWith(PlainReadError, StringComparison.Ordinal);

    public async Task<CompetitionTeams?> GetLeagueOfPlayerAsync(int playerId, CancellationToken cancellationToken = default)
    {
        var placeWarnings = new List<string>();
        var places = await players.PlacesOfAsync([playerId], placeWarnings, cancellationToken);

        if (!places.TryGetValue(playerId, out var place))
        {
            return null;
        }

        var (division, divisionPath, root, at) = await ReadDivisionAsync(playerId, place, cancellationToken);
        place = at;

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
            placeWarnings.Concat(ListIdentity.Warnings(identity, "team")).ToList() is { Count: > 0 } dropped ? dropped : null);
    }

    // The division under the place he was found at; when the game can't answer there (live 2026-12-10: reads under the player
    // search and the shortlist, "HumanPersonSearch.PersonList not sent in time", 500), the same read under the place the game's
    // search box holds him at, which answers for the same player.
    private async Task<(BridgeRecordDto<BridgeTeamDto> Division, string Path, BridgeQuery Root, PlayerPlace At)> ReadDivisionAsync(
        int playerId, PlayerPlace place, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadDivisionAtAsync(place, cancellationToken);
        }
        catch (GameUnavailableException first) when (IsPlainReadError(first))
        {
            // Only the game's plain read errors (a 400, or a 5xx not explained as busy) are tried elsewhere: a busy, closed or
            // slow game propagates as it is, so the caller tells the user to ask again and nothing is typed into the search box.
            var other = await players.PlaceInDatabaseSearchAsync(playerId, cancellationToken);

            if (other is not null && other.Path != place.Path)
            {
                try
                {
                    return await ReadDivisionAtAsync(other, cancellationToken);
                }
                catch (GameUnavailableException second) when (!IsPlainReadError(second))
                {
                    // A busy, closed or slow game is told as it is, not as a player the game couldn't place.
                    throw;
                }
                catch (GameUnavailableException)
                {
                    // Told with the first failure below.
                }
            }

            throw new PlayerNotLocatedException(
                first is GameItemNotFoundException
                    ? $"he is no longer {Where(place)}: the game's list changed since it listed him. Look him up again and retry ({first.Message})"
                    : $"the game couldn't read his club's division {Where(place)} ({FirstLine(first.Message)}), and the database search hasn't listed him: " +
                      "search_database him, then retry.",
                first);
        }
    }

    private async Task<(BridgeRecordDto<BridgeTeamDto> Division, string Path, BridgeQuery Root, PlayerPlace At)> ReadDivisionAtAsync(
        PlayerPlace place, CancellationToken cancellationToken)
    {
        var divisionPath = $"{place.Path}.{TeamConstants.PersonDivision}";
        var root = place.Root == GameConstants.GameRoot ? BridgeQuery.FromGame().WithHumanAndTeam() : BridgeQuery.FromHuman();

        var division = await bridge.GetRecordAsync<BridgeTeamDto>(
            place.On(root).Base(divisionPath).Props([GameConstants.UniqueId, GameConstants.Name]), cancellationToken);

        return (division, divisionPath, root, place);
    }

    private static string FirstLine(string message)
    {
        return message.Split('\n', 2)[0].Trim();
    }

    private static string Where(PlayerPlace place)
    {
        return place.Path.StartsWith(ScoutingConstants.Recommendations, StringComparison.Ordinal) ? "in the recommendations"
            : place.Path.StartsWith(ScoutingConstants.PersonSearch, StringComparison.Ordinal) ? "in the player search or the shortlist"
            : "where the game listed him";
    }
}
