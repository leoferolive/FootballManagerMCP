using FootballManager.Application.Interfaces;
using FootballManager.Domain.History;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.History;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// Reads players' past seasons through the MCPFM plugin. A player is reached where the scouting client found him (his
// squad, a scouting list, a search or a competition's stats); his career is two lists under him: one entry per season and
// club with the league line, and the same entries with a line per kind of competition.
internal sealed class PlayerHistoryBridgeClient(GameBridge bridge, IPlayerPlaces players) : IPlayerHistoryGameClient
{
    public async Task<PlayerHistoryReport> GetHistoryAsync(
        IReadOnlyCollection<int> playerIds, int seasons, bool leagueOnly, CancellationToken cancellationToken = default)
    {
        var report = new PlayerHistoryReport();
        var placeWarnings = new List<string>();

        // One player at a time, read right after he is found: the path to a player found through the game's search box is
        // positional in the search results, and finding the next one can retype the search and replace those results.
        foreach (var id in playerIds)
        {
            var places = await players.PlacesOfAsync([id], placeWarnings, cancellationToken);

            if (!places.TryGetValue(id, out var place))
            {
                report.NotFound.Add(id);
                continue;
            }

            report.Players.Add(await ReadPlayerAsync(id, place, seasons, leagueOnly, report.Warnings, cancellationToken));
        }

        report.Warnings.AddRange(placeWarnings.Where(warning => !report.Warnings.Contains(warning)));
        return report;
    }

    private async Task<PlayerHistory> ReadPlayerAsync(
        int id, PlayerPlace place, int seasons, bool leagueOnly, List<string> warnings, CancellationToken cancellationToken)
    {
        var totals = await bridge.GetRecordAsync<BridgeCareerTotalsDto>(
            place.Read().WithHumanAndTeam().Props(HistoryConstants.PlayerProperties), cancellationToken);

        var player = new PlayerHistory { PlayerId = id, Name = totals.Values.Name };

        // The game hides a career the user hasn't the right to see (it still answers the properties, with nothing in them).
        if (totals.Values.CanViewCareerStats == false)
        {
            player.Hidden = true;
            return player;
        }

        player.Career = totals.Values.Adapt<PlayerCareerTotals>();

        var list = await bridge.GetListAsync<BridgeSeasonEntryDto>(
            place.ReadList(HistoryConstants.LeagueSeasons).WithHumanAndTeam().Props(HistoryConstants.EntryProperties),
            cancellationToken,
            gapsExpected: true);

        // Newest first; a year counts once however many clubs the player had in it.
        var years = list.Items.Select(item => item.Values.Year).Distinct().ToList();
        player.SeasonsAvailable = years.Count;
        var kept = years.Take(seasons).ToHashSet();
        var indexes = Enumerable.Range(0, list.Items.Count).Where(i => kept.Contains(list.Items[i].Values.Year)).ToList();

        player.Seasons = indexes.Select(i => list.Items[i].Values.Adapt<PlayerSeasonEntry>()).ToList();

        if (!leagueOnly)
        {
            await AddCompetitionsAsync(place, player, indexes, warnings, cancellationToken);
        }

        return player;
    }

    // The lines of each kept entry, from the entry of the other list at the same place, once it is checked to be the same
    // season and club. The lists are matched by position, so a list that gained or lost an entry between the two reads (or
    // a season with a club the other list splits differently) shifts the indexes; the year-and-club check catches that and
    // falls back to the league line with a warning, but two entries of the same year and club at swapped positions would pass it.
    private async Task AddCompetitionsAsync(
        PlayerPlace place, PlayerHistory player, List<int> indexes, List<string> warnings, CancellationToken cancellationToken)
    {
        var all = await bridge.GetListAsync<BridgeSeasonIdentityDto>(
            place.ReadList(HistoryConstants.AllSeasons).WithHumanAndTeam().Props(HistoryConstants.EntryIdentity),
            cancellationToken,
            gapsExpected: true);

        for (var n = 0; n < indexes.Count; n++)
        {
            var entry = player.Seasons[n];
            var index = indexes[n];

            if (index >= all.Items.Count
                || all.Items[index].Values.Year != entry.Year
                || all.Items[index].Values.Club != entry.Club)
            {
                warnings.Add($"{player.Name ?? player.PlayerId.ToString()}: the game's list of all competitions doesn't line up with the league list at {entry.Year} {entry.Club}, so only his league line is given.");
                continue;
            }

            var lines = await bridge.GetListAsync<BridgeSeasonLineDto>(
                place.ReadList($"{HistoryConstants.Entry(HistoryConstants.AllSeasons, index)}.{HistoryConstants.SeasonStats}")
                    .WithHumanAndTeam()
                    .Props(HistoryConstants.LineStats),
                cancellationToken,
                gapsExpected: true);

            entry.Competitions = lines.Items.Select(line => line.Values.Adapt<PlayerSeasonLine>()).ToList();
        }
    }
}
