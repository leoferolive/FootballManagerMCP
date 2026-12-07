using System.Globalization;
using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Transfers;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Dtos.Status;
using FootballManager.Infrastructure.Dtos.Transfers;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// Reads the club's negotiations through the MCPFM plugin, read only. One squad read gives every player's contract end, status,
// offer count and the two lists (offers, and offers with interests); the clubs in those lists are references, so each distinct
// club is read once by a path into the list. The transfer activity screen gives the proposals with their numbers, the user's
// own among them. The game's date is read for the months a contract has left.
internal sealed class TransfersBridgeClient(GameBridge bridge) : ITransfersGameClient
{
    public async Task<TransferSituation> GetSituationAsync(CancellationToken cancellationToken = default)
    {
        var squad = await bridge.GetSquadAsync<BridgePlayerDto>(TransferConstants.SquadProperties, cancellationToken);
        var identity = await ListIdentity.RequireAsync(bridge, squad.Items, "players of the squad", tolerateSome: true, cancellationToken);
        var situation = new TransferSituation();

        if (identity.Labelled.Count > 0)
        {
            situation.Warnings.Add(
                $"The game didn't send the name of player {string.Join(", ", identity.Labelled)} (it may be busy), so only the id is given. Ask again in a moment.");
        }

        if (identity.Dropped > 0)
        {
            situation.Warnings.Add($"The game sent {identity.Dropped} player(s) without a name or id, so they're left out. Ask again in a moment.");
        }

        situation.GameDate = await ReadDateAsync(cancellationToken);
        await ReadSquadAsync(squad.Items, identity.Kept, situation, cancellationToken);
        await ReadActivityAsync(situation, cancellationToken);
        return situation;
    }

    private async Task<DateOnly?> ReadDateAsync(CancellationToken cancellationToken)
    {
        var record = await bridge.GetRecordAsync<BridgeGameDateDto>(
            BridgeQuery.FromGame().Props([StatusConstants.GameDate]), cancellationToken);

        return DateOnly.TryParse(record.Values.Date, CultureInfo.InvariantCulture, out var day) ? day : null;
    }

    // The squad's players, their offers and the clubs interested. A club's name is read once, through the first entry that
    // holds it; the club it answers must be the one the entry refers to, or the position of the player in the list is
    // not trusted and the club is left without a name.
    private async Task ReadSquadAsync(
        List<Dtos.BridgeRecordDto<BridgePlayerDto>> all, List<Dtos.BridgeRecordDto<BridgePlayerDto>> kept,
        TransferSituation situation, CancellationToken cancellationToken)
    {
        var clubs = new Dictionary<int, TransferClub>();
        var unnamed = new HashSet<int>();

        foreach (var item in kept)
        {
            var player = item.Values;
            var position = all.IndexOf(item);
            situation.Players.Add(player.Adapt<TransferSquadPlayer>());

            var offers = player.TransferOffers ?? [];
            var entries = player.TransferOffersAndInterests ?? [];
            var unanswered = (item.Pending ?? []).Concat((IEnumerable<string>?)item.Errors?.Keys ?? []).ToList();

            if (unanswered.Contains(TransferConstants.OffersList) || unanswered.Contains(TransferConstants.InterestsList))
            {
                situation.Warnings.Add($"The game didn't answer the offers of {player.Name}: they are left out. Ask again in a moment.");
            }
            else if (player.ActiveTransferOffersCount > 0 && offers.Count == 0)
            {
                situation.Warnings.Add($"{player.Name} has {player.ActiveTransferOffersCount} offer(s) by the game's count, but its list came back empty.");
            }

            for (var index = 0; index < offers.Count; index++)
            {
                var club = await ClubAsync(clubs, unnamed, offers[index].Club, $"{TransferConstants.OffersList}[{index}]", position, cancellationToken);
                var offer = offers[index].Adapt<TransferOffer>();
                offer.PlayerId = player.Id;
                offer.PlayerName = player.Name;
                offer.Club = club;
                offer.Source = TransferOffer.SquadListSource;
                situation.IncomingOffers.Add(offer);
            }

            // Every offer is also in the list with the interests; what's only there is interest. The offer's club says which.
            var offered = offers.Select(o => o.Club?.Index).ToHashSet();

            for (var index = 0; index < entries.Count; index++)
            {
                if (offered.Contains(entries[index].Club?.Index))
                {
                    continue;
                }

                var club = await ClubAsync(clubs, unnamed, entries[index].Club, $"{TransferConstants.InterestsList}[{index}]", position, cancellationToken);
                var interest = entries[index].Adapt<TransferInterest>();
                interest.PlayerId = player.Id;
                interest.PlayerName = player.Name;
                interest.Club = club;
                situation.Interests.Add(interest);
            }
        }

        if (unnamed.Count > 0)
        {
            situation.Warnings.Add($"The game didn't give the name of {unnamed.Count} club(s) in the offers and interests; they come with no name.");
        }
    }

    private async Task<TransferClub?> ClubAsync(
        Dictionary<int, TransferClub> clubs, HashSet<int> unnamed, Dtos.BridgeReferenceDto? reference, string list, int position,
        CancellationToken cancellationToken)
    {
        if (reference?.Index is not { } index)
        {
            return null;
        }

        if (clubs.TryGetValue(index, out var known))
        {
            return known;
        }

        var club = new TransferClub();

        try
        {
            var record = await bridge.GetRecordAsync<BridgeClubDto>(
                BridgeQuery.FromHuman().WithHumanAndTeam()
                    .Base($"Team.Players[{position}].{list}.{TransferConstants.Club}")
                    .Props([GameConstants.UniqueId, GameConstants.Name]),
                cancellationToken);

            if (record.Source?.Index == index && !string.IsNullOrWhiteSpace(record.Values.Name))
            {
                club.Id = record.Values.Id;
                club.Name = record.Values.Name;
            }
            else
            {
                unnamed.Add(index);
            }
        }
        catch (GameUnavailableException)
        {
            // The offer stays; only the club's name is missing.
            unnamed.Add(index);
        }

        clubs[index] = club;
        return club;
    }

    // The transfer activity screen: a person per proposal, either way. A proposal to buy is the user's own offer; one to buy from
    // the user's club is an offer on his player. Anything else (neither club is the user's) is left out with a warning.
    private async Task ReadActivityAsync(TransferSituation situation, CancellationToken cancellationToken)
    {
        try
        {
            var own = await bridge.GetRecordAsync<BridgeClubDto>(
                BridgeQuery.FromHuman().WithHumanAndTeam().Base(TransferConstants.OwnClub).Props([GameConstants.UniqueId]), cancellationToken);

            var people = await bridge.GetRecordAsync<BridgeActivityDto>(
                BridgeQuery.FromHuman().WithHumanAndTeam().Base(TransferConstants.Activity).Props([TransferConstants.ActivityPlayers]),
                cancellationToken);

            if (own.Values.Id is not { } ownClub)
            {
                situation.Warnings.Add("The game didn't give the user's club id, so the offers the user made couldn't be told from those received.");
                return;
            }

            if (people.Values.People is null)
            {
                situation.Warnings.Add("The game didn't answer the transfer activity screen's list: the offers the user made are unknown.");
                return;
            }

            var outgoing = new List<TransferOffer>();
            var skipped = 0;

            for (var person = 0; person < people.Values.People.Count; person++)
            {
                var personPath = $"{TransferConstants.Activity}.{TransferConstants.ActivityPlayers}[{person}]";
                var row = await bridge.GetRecordAsync<BridgeActivityPersonDto>(
                    BridgeQuery.FromHuman().WithHumanAndTeam().Base(personPath).Props([TransferConstants.ActivityOffers]), cancellationToken);

                for (var index = 0; index < (row.Values.Offers?.Count ?? 0); index++)
                {
                    var record = await bridge.GetRecordAsync<BridgeActivityOfferDto>(
                        BridgeQuery.FromHuman().WithHumanAndTeam()
                            .Base($"{personPath}.{TransferConstants.ActivityOffers}[{index}]")
                            .Props(TransferConstants.ActivityOfferProperties),
                        cancellationToken);

                    var dto = record.Values;
                    var offer = dto.Adapt<TransferOffer>();
                    offer.Source = TransferOffer.TransferActivitySource;

                    if (dto.BuyingClubId == ownClub)
                    {
                        offer.Club = new TransferClub { Id = dto.SellingClubId, Name = dto.SellingClubName };
                        outgoing.Add(offer);
                    }
                    else if (dto.SellingClubId == ownClub)
                    {
                        offer.Club = new TransferClub { Id = dto.BuyingClubId, Name = dto.BuyingClubName };

                        // The player's own list may already hold this offer.
                        if (!situation.IncomingOffers.Any(o => o.PlayerId == offer.PlayerId && o.Club?.Id == offer.Club.Id))
                        {
                            situation.IncomingOffers.Add(offer);
                        }
                    }
                    else
                    {
                        skipped++;
                    }
                }
            }

            situation.OutgoingOffers = outgoing;

            if (skipped > 0)
            {
                situation.Warnings.Add($"{skipped} proposal(s) of the transfer activity screen involve neither the user's club as buyer nor as seller and are left out.");
            }
        }
        catch (GameUnavailableException exception)
        {
            situation.Warnings.Add($"The transfer activity screen couldn't be read, so the offers the user made are unknown: {exception.Message}");
        }
        catch (JsonException exception)
        {
            situation.Warnings.Add($"The transfer activity screen's answer wasn't understood, so the offers the user made are unknown: {exception.Message}");
        }
    }
}
