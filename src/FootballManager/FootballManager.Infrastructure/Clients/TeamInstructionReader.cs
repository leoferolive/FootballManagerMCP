using System.Globalization;
using FootballManager.Domain.Tactics.Editing;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Tactics.Editing;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// The active tactic's team instructions by key, each with the options the tactics screen offers and the one the
// tactic holds. The tactic holds an option as its property id, read per instruction id.
internal sealed class TeamInstructionReader(GameBridge bridge, GameVocabulary vocabulary)
{
    public Task<List<TeamInstructionOptions>> ReadAsync(CancellationToken cancellationToken)
    {
        return ReadAsync(BridgeQuery.OnActiveTactic(), cancellationToken);
    }

    /// <summary>The same read of another tactic: <paramref name="tactic"/> is the query on it, e.g. the match's own.</summary>
    public async Task<List<TeamInstructionOptions>> ReadAsync(BridgeQuery tactic, CancellationToken cancellationToken)
    {
        var catalog = vocabulary.TeamInstructionsAsync(cancellationToken);
        var values = bridge.GetListAsync<BridgeInstructionValueDto>(
            tactic
                .Each(TacticConstants.TeamInstructionId, 0, TacticConstants.TeamInstructionIdCount - 1)
                .Props([TacticConstants.SelectedTeamInstruction]),
            cancellationToken,
            gapsExpected: true);

        await Task.WhenAll(catalog, values);

        // The rows come in instruction id order.
        var held = (await values).Items;
        var entries = (await catalog).Where(entry => entry.Instruction is not null && entry.TeamInstructionId is not null).ToList();
        var chosen = entries.ToDictionary(entry => entry, entry => held.ElementAtOrDefault(entry.TeamInstructionId!.Value)?.Values.TeamInstruction);

        // A tactic can hold an option the screen lists under another name (a style's reset sets CrossingStyleNone where
        // the screen offers CrossingNone): those go by the game's property name, then by the key the screen offers. A
        // "...None" the screen has no option for, or an id the game names nothing, reads as null: no instruction set,
        // which set_tactic can't write.
        var unlisted = chosen.Values.OfType<ulong>().Where(id => !entries.Any(entry => entry.Options.Any(option => option.Id == id))).ToList();
        var names = await bridge.GetNamesAsync(unlisted, cancellationToken);

        return entries.Select(entry =>
        {
            var instruction = entry.Adapt<TeamInstructionOptions>();
            var id = chosen[entry];
            instruction.Current = Key(entry, id, names);
            return instruction;
        }).ToList();
    }

    /// <summary>The key of the catalog's option with <paramref name="id"/>, or null.</summary>
    public static string? OptionKey(BridgeTeamInstructionDto entry, ulong? id)
    {
        return id is null ? null : entry.Options.FirstOrDefault(option => option.Id == id)?.Option;
    }

    /// <summary>
    /// The key for the option id a tactic holds: the screen's option, else the game's name for the id taken through
    /// <see cref="Listed"/>; null when the id is null, has no name, or means no instruction.
    /// </summary>
    public static string? Key(BridgeTeamInstructionDto entry, ulong? id, Dictionary<string, string?> names)
    {
        if (OptionKey(entry, id) is { } listed)
        {
            return listed;
        }

        return id is { } value && names.GetValueOrDefault(Format(value)) is { } name ? Listed(entry, name) : null;
    }

    /// <summary>
    /// What a write left in the tactic, for comparing with what was asked: <see cref="Key"/>, or when that is null for a
    /// value the tactic holds, the game's name for it (or the id), so an option other than the one asked for never reads
    /// as "nothing held" (which a write treats as success).
    /// </summary>
    public static string? Written(BridgeTeamInstructionDto entry, ulong? id, Dictionary<string, string?> names)
    {
        return Key(entry, id, names) ?? (id is { } value ? names.GetValueOrDefault(Format(value)) ?? Format(value) : null);
    }

    /// <summary>The ids of <paramref name="ids"/> the entry's options don't list.</summary>
    public static List<ulong> Unlisted(BridgeTeamInstructionDto entry, IEnumerable<ulong?> ids)
    {
        return ids.OfType<ulong>().Where(id => entry.Options.All(option => option.Id != id)).ToList();
    }

    /// <summary>
    /// The key tactic edits take for a property name the tactic holds but the screen doesn't list: the screen's own
    /// "none" option when the name is a "...None" one (the game's reset), else the name itself. A "...None" name with
    /// no "none" option on the screen means no instruction (null).
    /// </summary>
    public static string? Listed(BridgeTeamInstructionDto entry, string? name)
    {
        if (name is null || !name.EndsWith("None", StringComparison.Ordinal))
        {
            return name;
        }

        return entry.Options.FirstOrDefault(option => option.Option?.EndsWith("None", StringComparison.Ordinal) == true)?.Option;
    }

    private static string Format(ulong value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
