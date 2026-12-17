using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Players;
using FootballManager.Domain.Transfers;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// Reads a single player's profile through the MCPFM plugin. The game has no lookup by id, so the player is found where the
// tools have listed him (the club's squad, the scouting lists, the player search, a competition's stats or squads, the game's
// search box: IPlayerPlaces) and then read in up to three records at that place, all with the user's manager and team as
// contexts so FM's fog of war applies: what the scouts know of him (as get_scouted_players reads it), his bio and public
// contract (every player has them), and, for the user's own squad, the contract's private side (as the transfer report).
//
// The cost of finding him is the places' own: the club's squad and scouting lists are cheap, the player search is asked for
// the place it last listed him at, and the game's search box (the last resort) can retype a search_database query.
internal sealed class PlayerProfileBridgeClient(GameBridge bridge, GameVocabulary vocabulary, IPlayerPlaces places) : IPlayerGameClient
{
    private const string PlainReadError = "The game couldn't answer (";

    // The game's plain read errors: its 400 (nothing there to read, or a query it didn't understand) or a 5xx it didn't explain as busy.
    private static bool IsPlainReadError(GameUnavailableException exception) =>
        exception is GameItemNotFoundException or GameQueryNotUnderstoodException || exception.Message.StartsWith(PlainReadError, StringComparison.Ordinal);
    private static readonly string OwnSquad = $"{TeamConstants.OwnTeam}.{TeamConstants.Players}[";

    public async Task<PlayerProfile?> GetPlayerAsync(
        int playerId,
        IReadOnlyCollection<AttributeDefinition> attributes,
        bool includeAbility,
        bool includeStats,
        bool includeReport,
        CancellationToken cancellationToken = default)
    {
        var placeWarnings = new List<string>();
        var found = await places.PlacesOfAsync([playerId], placeWarnings, cancellationToken);

        if (!found.TryGetValue(playerId, out var place))
        {
            return null;
        }

        var profile = await ReadWithFallbackAsync(
            playerId, place, attributes, includeAbility, includeStats, includeReport, cancellationToken);
        profile?.Warnings.AddRange(placeWarnings);
        return profile;
    }

    private async Task<PlayerProfile?> ReadWithFallbackAsync(
        int playerId, PlayerPlace place, IReadOnlyCollection<AttributeDefinition> attributes, bool includeAbility, bool includeStats,
        bool includeReport, CancellationToken cancellationToken)
    {
        var keys = vocabulary.KeysAsync(cancellationToken);
        var statusKeys = vocabulary.StatusKeysAsync(cancellationToken);

        try
        {
            return await ReadAsync(playerId, place, attributes, includeAbility, includeStats, includeReport, await keys, await statusKeys, cancellationToken);
        }
        catch (GameUnavailableException first) when (IsPlainReadError(first))
        {
            // Only the game's plain read errors (a 400, or a 5xx not explained as busy) are tried elsewhere: a busy, closed or
            // slow game propagates as it is. The path through a place can have moved on since the player was listed there.
            var other = await places.PlaceInDatabaseSearchAsync(playerId, cancellationToken);

            if (other is null || other.Path == place.Path)
            {
                throw;
            }

            return await ReadAsync(playerId, other, attributes, includeAbility, includeStats, includeReport, await keys, await statusKeys, cancellationToken);
        }
    }

    private async Task<PlayerProfile?> ReadAsync(
        int playerId, PlayerPlace place, IReadOnlyCollection<AttributeDefinition> attributes, bool includeAbility, bool includeStats,
        bool includeReport, TacticKeys keys, Dictionary<long, string> statusKeys, CancellationToken cancellationToken)
    {
        var scouted = bridge.GetRecordAsync<BridgeScoutedPlayerDto>(
            place.Read().WithHumanAndTeam().Props(ScoutedPaths(attributes, includeAbility, includeReport)), cancellationToken);
        var bio = bridge.GetRecordAsync<BridgePlayerBioDto>(
            place.Read().WithHumanAndTeam().Props(BioPaths(includeStats)), cancellationToken);

        var isOwn = place.Root == GameConstants.HumanRoot && place.Path.StartsWith(OwnSquad, StringComparison.Ordinal);
        var own = isOwn
            ? bridge.GetRecordAsync<BridgePlayerDto>(
                place.Read().WithHumanAndTeam().Props(PlayerProfileConstants.OwnClubProperties), cancellationToken)
            : null;

        await Task.WhenAll([scouted, bio, .. own is null ? Array.Empty<Task>() : [own]]);

        var scoutedRecord = await scouted;
        var bioRecord = await bio;

        // A place found through a position can have moved on: the record read there must be the player asked for.
        if (!IsPlayer(playerId, scoutedRecord.Values.Id, bioRecord.Values.Id, own is null ? null : (await own).Values.Id))
        {
            return null;
        }

        var profile = scoutedRecord.Values
            .BuildAdapter()
            .AddParameters(MappingConfig.TacticKeysParameter, keys)
            .AddParameters(MappingConfig.StatusKeysParameter, statusKeys)
            .AdaptToType<PlayerProfile>();

        MappingConfig.AddBio(profile, bioRecord.Values);
        profile.IsOwnClub = isOwn;

        // The scouting report's level means nothing for a player of the user's own club (the game gives 0/5 "none" there): left out
        // rather than read as "the scouts know nothing of him".
        if (isOwn)
        {
            profile.KnowledgeLevel = null;
            profile.KnowledgeMax = null;
            profile.Knowledge = null;
        }

        var warnings = profile.Warnings;
        var unanswered = (bioRecord.Pending ?? []).Concat((IEnumerable<string>?)bioRecord.Errors?.Keys ?? []).ToList();

        if (unanswered.Contains(GameConstants.IsInjured) || unanswered.Contains(PlayerProfileConstants.CurrentInjury))
        {
            warnings.Add("The game left his injury unanswered (it may be busy): isInjured and injury are unknown, not false or none.");
        }

        if (unanswered.Contains(PlayerProfileConstants.Traits))
        {
            warnings.Add("The game left his traits unanswered (it may be busy): an empty list is unknown, not none.");
        }

        if (unanswered.Intersect(ContractConstants.Properties).Any())
        {
            warnings.Add("The game left part of his contract unanswered (it may be busy): a missing contract value is unknown, not none.");
        }

        if (own is not null && profile.TrialUntil is null)
        {
            var ownRecord = await own;
            var squad = ownRecord.Values.Adapt<TransferSquadPlayer>();
            profile.SquadStatus = squad.SquadStatus;
            profile.RenewalAdvice = squad.RenewalAdvice;
            profile.Bonuses = squad.Bonuses;
            profile.Clauses = squad.Clauses;

            if ((ownRecord.Pending ?? []).Any(path => path is ContractConstants.Bonuses or ContractConstants.Clauses or ContractConstants.SquadStatus))
            {
                warnings.Add("The game left his squad role, bonuses or clauses unanswered (it may be busy): ask again.");
            }
        }

        return profile;
    }

    // Any record whose id is known and differs means the place moved on: none of the data may be attached to the player asked for.
    // At least one record must confirm him, since a read with no id at all can't be told from another player's.
    internal static bool IsPlayer(int playerId, params int?[] ids)
    {
        var known = ids.Where(id => id is not null).ToList();

        return known.Count > 0 && known.All(id => id == playerId);
    }

    // What get_scouted_players reads of one player, so the same values come back under the same names.
    private static List<string> ScoutedPaths(IReadOnlyCollection<AttributeDefinition> attributes, bool includeAbility, bool includeReport)
    {
        var paths = new List<string>(ScoutingConstants.PlayerBasics);

        foreach (var attribute in attributes)
        {
            paths.Add(GameConstants.AttributeMin(attribute));
            paths.Add(GameConstants.AttributeMax(attribute));
        }

        if (includeAbility)
        {
            paths.Add(GameConstants.CurrentAbility);
            paths.Add(GameConstants.PotentialAbility);
        }

        if (includeReport)
        {
            paths.AddRange(ScoutingConstants.PlayerReport);
        }

        return paths;
    }

    private static List<string> BioPaths(bool includeStats)
    {
        var paths = new List<string>(PlayerProfileConstants.BioProperties);

        if (includeStats)
        {
            paths.AddRange(GameConstants.PlayerSeasonStats);
        }

        return [.. paths.Distinct()];
    }
}
