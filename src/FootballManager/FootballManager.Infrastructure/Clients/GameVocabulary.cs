using System.Text.Json;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Tactics.Editing;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Infrastructure.Clients;

// What the game calls the things a tactic holds as numbers, read once per request: its enums for styles, mentalities,
// formations and roles, and the tactics screen's catalogs of team and player instructions; and its names for a player's
// status flags.
internal sealed class GameVocabulary(GameBridge bridge)
{
    private Task<TacticKeys>? _keys;
    private Task<Dictionary<long, string>>? _statusKeys;
    private Task<Dictionary<long, string>>? _ineligibilityKeys;
    private Task<List<BridgeTeamInstructionDto>>? _teamInstructions;
    private Task<List<BridgePlayerInstructionGroupDto>>? _playerInstructions;

    public Task<TacticKeys> KeysAsync(CancellationToken cancellationToken)
    {
        return _keys ??= LoadKeysAsync(cancellationToken);
    }

    /// <summary>The game's names for a player's status flags (FM.UI.PlayerStatusFlag), by value.</summary>
    public Task<Dictionary<long, string>> StatusKeysAsync(CancellationToken cancellationToken)
    {
        return _statusKeys ??= LoadStatusKeysAsync(cancellationToken);
    }

    /// <summary>
    /// The game's names for a player's ineligibility reasons (FM.UI.PlayerIneligibilityReasonFlag), by value. Read on its own
    /// and never fatal: a game without the enum gives an empty set (a failing read would otherwise take the status names with it).
    /// </summary>
    public Task<Dictionary<long, string>> IneligibilityKeysAsync(CancellationToken cancellationToken)
    {
        return _ineligibilityKeys ??= LoadIneligibilityKeysAsync(cancellationToken);
    }

    /// <summary>The game only has these once its tactics screen has been opened.</summary>
    public Task<List<BridgeTeamInstructionDto>> TeamInstructionsAsync(CancellationToken cancellationToken)
    {
        return _teamInstructions ??= bridge.GetJsonAsync<List<BridgeTeamInstructionDto>>("/instructions", cancellationToken);
    }

    public Task<List<BridgePlayerInstructionGroupDto>> PlayerInstructionsAsync(CancellationToken cancellationToken)
    {
        return _playerInstructions ??= bridge.GetJsonAsync<List<BridgePlayerInstructionGroupDto>>("/player-instructions", cancellationToken);
    }

    private async Task<TacticKeys> LoadKeysAsync(CancellationToken cancellationToken)
    {
        var enums = await bridge.GetJsonAsync<Dictionary<string, Dictionary<string, JsonElement>>>(
            $"/enums?types={Uri.EscapeDataString(string.Join(',', TacticConstants.Enums))}", cancellationToken);

        return TacticKeys.From(enums);
    }

    private async Task<Dictionary<long, string>> LoadIneligibilityKeysAsync(CancellationToken cancellationToken)
    {
        try
        {
            var enums = await bridge.GetJsonAsync<Dictionary<string, Dictionary<string, long>>>(
                $"/enums?types={Uri.EscapeDataString(GameConstants.IneligibilityReasonsEnum)}", cancellationToken);

            var keys = new Dictionary<long, string>();

            foreach (var (name, value) in enums.GetValueOrDefault(GameConstants.IneligibilityReasonsEnum) ?? [])
            {
                keys.TryAdd(value, name);
            }

            return keys;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The fallback keys ("Suspended", "Ineligible") stand in.
            return [];
        }
    }

    private async Task<Dictionary<long, string>> LoadStatusKeysAsync(CancellationToken cancellationToken)
    {
        var enums = await bridge.GetJsonAsync<Dictionary<string, Dictionary<string, long>>>(
            $"/enums?types={Uri.EscapeDataString(GameConstants.StatusFlagsEnum)}", cancellationToken);

        var keys = new Dictionary<long, string>();

        foreach (var (name, value) in enums.GetValueOrDefault(GameConstants.StatusFlagsEnum) ?? [])
        {
            keys.TryAdd(value, name);
        }

        return keys;
    }
}
