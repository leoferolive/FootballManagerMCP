using System.Collections.Concurrent;
using FootballManager.Domain.Scouting;

namespace FootballManager.Infrastructure.Clients;

// The focuses removed through the API, kept for the life of the process. The game's focus list keeps a removed focus's
// record under its id, and when it gives that id to a newer focus it goes on showing the removed one for a while: an
// entry that still reads as a focus removed here is that stale record, not a focus of the club.
internal sealed class RemovedFocusLog
{
    private readonly ConcurrentDictionary<(string? Target, int Id), (string Name, string? CreatedText)> _removed = new();

    // The log is per game target: the PC's and the Deck's saves can hold the same id with the same name.
    public void Add(RecruitmentFocus focus, string? target = null)
    {
        _removed[(target, focus.Id)] = (focus.Name, focus.CreatedText);
    }

    /// <summary>
    /// Flags the focuses still showing as one removed here. An id that shows something else again is the game's list
    /// refreshed, and is forgotten.
    /// </summary>
    public void Flag(IEnumerable<RecruitmentFocus> focuses, string? target = null)
    {
        foreach (var focus in focuses)
        {
            if (!_removed.TryGetValue((target, focus.Id), out var removed))
            {
                continue;
            }

            if (removed.Name == focus.Name && removed.CreatedText == focus.CreatedText)
            {
                focus.ShowsRemovedFocus = true;
            }
            else
            {
                _removed.TryRemove((target, focus.Id), out _);
            }
        }
    }
}
