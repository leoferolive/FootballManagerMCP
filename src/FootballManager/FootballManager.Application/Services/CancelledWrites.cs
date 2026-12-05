using Microsoft.Extensions.Logging;

namespace FootballManager.Application.Services;

/// <summary>
/// A client that cancels a write after it began never sees the report (it gave up the call), so what was applied is
/// logged here instead, where someone can read it.
/// </summary>
internal static class CancelledWrites
{
    public static void Log(ILogger? logger, string tool, IEnumerable<string> applied, IEnumerable<string> notes)
    {
        logger?.LogWarning("{Tool} was cancelled by the client after writing to the game. Applied: [{Applied}]. Notes: [{Notes}]",
            tool, string.Join("; ", applied), string.Join(" ", notes));
    }
}
