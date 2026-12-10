namespace FootballManager.Application.Interfaces;

/// <summary>
/// Writes the active tactic's set pieces in the running game, the way the Set Pieces screen's own controls do. A taker list
/// is named by kind (<see cref="Domain.Tactics.SetPieceKinds"/>) and foot ("left" or "right"); a person by the game's
/// database index. Throws <see cref="Exceptions.GameUnavailableException"/> when the game can't be reached, and
/// <see cref="Exceptions.GameRejectedException"/> when it refuses a write. Each call only sends: the caller reads back.
/// </summary>
public interface ISetPieceEditorGameClient
{
    /// <summary>The game's database index of each first-team player by FM id; ids that aren't in the squad are left out.</summary>
    Task<Dictionary<int, int>> GetGameIndexesAsync(IReadOnlyCollection<int> playerIds, CancellationToken cancellationToken = default);

    /// <summary>Takes the taker at <paramref name="position"/> off the list.</summary>
    Task RemoveTakerAsync(string kind, string foot, int position, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks what an add needs (the kind's tactical type and a reference to each person) without sending anything; throws
    /// <see cref="Exceptions.GameRejectedException"/> naming what is missing, so a plan can refuse before any write.
    /// </summary>
    Task PrepareAddAsync(string kind, string foot, IReadOnlyList<int> gameIndexes, CancellationToken cancellationToken = default);

    /// <summary>Adds the players (by game index) to the end of the list, as the screen's add button does.</summary>
    Task AddTakersAsync(string kind, string foot, IReadOnlyList<int> gameIndexes, CancellationToken cancellationToken = default);

    Task MoveTakerAsync(string kind, string foot, int from, int to, CancellationToken cancellationToken = default);

    /// <summary>Asks the set-piece coach or assistant to fill the lists of <paramref name="feet"/> ("left", "right" or "both").</summary>
    Task AskAssistantAsync(string kind, string feet, CancellationToken cancellationToken = default);

    Task MovePenaltyTakerAsync(int from, int to, CancellationToken cancellationToken = default);

    /// <summary>Gives a routine's spot the instruction labelled <paramref name="label"/> among the options it offers.</summary>
    Task SetInstructionAsync(string kind, int routine, int category, int slot, string label, CancellationToken cancellationToken = default);

    /// <summary>Drags a routine's spot onto another, as the screen's drag and drop does.</summary>
    Task MoveSpotAsync(string kind, int routine, int fromCategory, int fromSlot, int toCategory, int toSlot, CancellationToken cancellationToken = default);
}
