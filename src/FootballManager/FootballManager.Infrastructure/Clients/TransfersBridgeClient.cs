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

        situation.Warnings.AddRange(ListIdentity.Warnings([.. identity.Labelled.Cast<object>()], identity.Dropped, "player"));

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
        var contractUnknown = new List<string>();
        var listingUnknown = new List<string>();

        foreach (var item in kept)
        {
            var player = item.Values;
            var position = all.IndexOf(item);
            situation.Players.Add(player.Adapt<TransferSquadPlayer>());

            var offers = player.TransferOffers ?? [];
            var entries = player.TransferOffersAndInterests ?? [];
            var unanswered = (item.Pending ?? []).Concat((IEnumerable<string>?)item.Errors?.Keys ?? []).ToList();

            var offersUnanswered = unanswered.Contains(TransferConstants.OffersList);

            if (unanswered.Any(path => path is ContractConstants.EndDate or ContractConstants.HasEndDate))
            {
                contractUnknown.Add(player.Name ?? player.Id?.ToString(CultureInfo.InvariantCulture) ?? "?");
            }

            if (unanswered.Any(path => path is ContractConstants.TransferStatus or TransferConstants.LoanStatus))
            {
                listingUnknown.Add(player.Name ?? player.Id?.ToString(CultureInfo.InvariantCulture) ?? "?");
            }

            if (offersUnanswered || unanswered.Contains(TransferConstants.InterestsList))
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
            // Without the offers list nothing tells them apart, so the interests are left unknown (the warning above says so).
            var offered = offers.Select(o => o.Club?.Index).OfType<int>().ToHashSet();

            for (var index = 0; index < entries.Count && !offersUnanswered; index++)
            {
                if (entries[index].Club?.Index is { } clubIndex && offered.Contains(clubIndex))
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

        if (contractUnknown.Count > 0)
        {
            situation.Warnings.Add($"The game didn't answer the contract end of {string.Join(", ", contractUnknown)}: expiringContracts may be incomplete. Ask again in a moment.");
        }

        if (listingUnknown.Count > 0)
        {
            situation.Warnings.Add($"The game didn't answer the transfer or loan status of {string.Join(", ", listingUnknown)}: listed may be incomplete. Ask again in a moment.");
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
    // the user's club is an offer on his player. Anything else (neither club is the user's) is left out with a warning. A record
    // the game sent without its person or without either club is an anomaly (seen while it processes): the game is then asked what
    // it is doing; busy leaves the section unknown, idle leaves the record out, counted in a warning.
    private async Task ReadActivityAsync(TransferSituation situation, CancellationToken cancellationToken)
    {
        const string incomplete = " Offers received that come from this screen may be incomplete, and the offers from the players' lists may lack"
            + " offerId, status, canAccept, canStall and terms (some may have been filled in before the failure, others not).";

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
            var seen = new HashSet<int>();
            var skipped = 0;
            var unreadable = 0;
            var unpaired = 0;
            var paired = new HashSet<TransferOffer>(ReferenceEqualityComparer.Instance);
            string? busy = null;

            for (var person = 0; person < people.Values.People.Count && busy is null; person++)
            {
                var personPath = $"{TransferConstants.Activity}.{TransferConstants.ActivityPlayers}[{person}]";
                var row = await bridge.GetRecordAsync<BridgeActivityPersonDto>(
                    BridgeQuery.FromHuman().WithHumanAndTeam().Base(personPath).Props([TransferConstants.ActivityOffers]), cancellationToken);

                if (row.Values.Offers is null)
                {
                    // Not zero offers: the game didn't say.
                    busy = await bridge.BusyMessageAsync(cancellationToken);
                    unreadable += busy is null ? 1 : 0;
                    continue;
                }

                for (var index = 0; index < row.Values.Offers.Count && busy is null; index++)
                {
                    var record = await bridge.GetRecordAsync<BridgeActivityOfferDto>(
                        BridgeQuery.FromHuman().WithHumanAndTeam()
                            .Base($"{personPath}.{TransferConstants.ActivityOffers}[{index}]")
                            .Props(TransferConstants.ActivityOfferProperties),
                        cancellationToken);

                    var dto = record.Values;
                    var unanswered = (record.Pending ?? []).Concat((IEnumerable<string>?)record.Errors?.Keys ?? []).ToList();

                    // A club id the game didn't answer is unknown, not "someone else": unless the other side is the user's club,
                    // the row can't be told from an unrelated proposal.
                    var buyingKnown = dto.BuyingClubId is not null && !unanswered.Contains(TransferConstants.BuyingClubId);
                    var sellingKnown = dto.SellingClubId is not null && !unanswered.Contains(TransferConstants.SellingClubId);
                    var indeterminate = (!buyingKnown && !(sellingKnown && dto.SellingClubId == ownClub))
                        || (!sellingKnown && !(buyingKnown && dto.BuyingClubId == ownClub));

                    if (dto.PlayerId is null || unanswered.Contains(TransferConstants.OfferPlayerId) || indeterminate)
                    {
                        busy = await bridge.BusyMessageAsync(cancellationToken);
                        unreadable += busy is null ? 1 : 0;
                        continue;
                    }

                    if (dto.Id is { } id && !seen.Add(id))
                    {
                        continue;
                    }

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

                        // The player's own list may already hold this offer: the screen's record then fills in what the list lacks.
                        // Paired only when exactly one entry of the list not yet paired has the same club and type; otherwise
                        // the record stays its own entry, and if the list has any entry from that club, a warning says so.
                        var sameClub = situation.IncomingOffers
                            .Where(o => o.Source == TransferOffer.SquadListSource
                                && o.PlayerId == offer.PlayerId && o.Club?.Id is not null && o.Club.Id == offer.Club.Id)
                            .ToList();
                        var candidates = sameClub
                            .Where(o => !paired.Contains(o) && o.Type is not null
                                && string.Equals(o.Type, offer.Type, StringComparison.OrdinalIgnoreCase))
                            .ToList();

                        if (candidates.Count == 1)
                        {
                            // Tracked here, not by the offer id, which the game may leave unanswered.
                            paired.Add(candidates[0]);
                            FillIn(candidates[0], offer);
                        }
                        else
                        {
                            unpaired += sameClub.Count > 0 ? 1 : 0;
                            situation.IncomingOffers.Add(offer);
                        }
                    }
                    else
                    {
                        skipped++;
                    }
                }
            }

            if (busy is not null)
            {
                situation.Warnings.Add($"The transfer activity screen couldn't be read, so the offers the user made are unknown: {busy}{incomplete}");
                return;
            }

            situation.OutgoingOffers = outgoing;

            if (unreadable > 0)
            {
                situation.Warnings.Add(
                    $"{unreadable} proposal(s) of the transfer activity screen couldn't be read (the game sent them without the player or the clubs) and are left out: the offers the user made may be incomplete. Ask again in a moment.");
            }

            if (unpaired > 0)
            {
                situation.Warnings.Add(
                    $"{unpaired} offer(s) of the transfer activity screen couldn't be paired with one entry of the player's offer list (same club, but a different type, several entries or one already paired): they are listed on their own (source transferActivity), and an unpaired list entry from that club lacks offerId, canAccept, canStall and terms.");
            }

            if (skipped > 0)
            {
                situation.Warnings.Add($"{skipped} proposal(s) of the transfer activity screen involve neither the user's club as buyer nor as seller and are left out.");
            }
        }
        catch (GameUnavailableException exception)
        {
            situation.Warnings.Add($"The transfer activity screen couldn't be read, so the offers the user made are unknown: {exception.Message}{incomplete}");
        }
        catch (JsonException exception)
        {
            situation.Warnings.Add($"The transfer activity screen's answer wasn't understood, so the offers the user made are unknown: {exception.Message}{incomplete}");
        }
    }

    // The player's list gives the date and text only; the activity screen's record of the same offer has the game's numbers, the
    // stage, the answers allowed and the terms. Its fee replaces the list's text, which says the same without the number; the type
    // text is the same (that is how they were paired).
    private static void FillIn(TransferOffer listed, TransferOffer screen)
    {
        listed.OfferId = screen.OfferId;
        listed.TypeId = screen.TypeId;
        listed.Fee = screen.Fee?.Amount is null ? listed.Fee : screen.Fee;
        listed.Wage = screen.Wage ?? listed.Wage;
        listed.Status = screen.Status;
        listed.StatusId = screen.StatusId;
        listed.RequiresResponse = screen.RequiresResponse;
        listed.CanRejectCancelWithdraw = screen.CanRejectCancelWithdraw;
        listed.CanAccept = screen.CanAccept;
        listed.CanStall = screen.CanStall;
        listed.Terms = screen.Terms;
    }
}
