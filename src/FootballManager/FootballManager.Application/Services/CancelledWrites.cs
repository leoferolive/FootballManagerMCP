using Microsoft.Extensions.Logging;

namespace FootballManager.Application.Services;

/// <summary>
/// A client that cancels a write after it began never sees the report (it gave up the call), so what was applied is
/// logged here instead, where someone can read it.
/// </summary>
internal static class CancelledWrites
{
    /// <summary>Called when anything reached the game: a step done, or one sent that it didn't confirm (unknown).</summary>
    public static void Log(ILogger? logger, string tool, string summary, IEnumerable<string> applied, IEnumerable<string> notes)
    {
        logger?.LogWarning("{Tool} was cancelled by the client after writing to the game. Summary: {Summary}. Applied: [{Applied}]. Notes: [{Notes}]",
            tool, summary, string.Join("; ", applied), string.Join(" ", notes));
    }
}
