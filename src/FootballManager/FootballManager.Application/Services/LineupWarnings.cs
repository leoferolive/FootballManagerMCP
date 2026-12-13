using FootballManager.Application.Interfaces;

namespace FootballManager.Application.Services;

/// <summary>
/// The warning for a next match whose starting eleven is empty or incomplete (the game clears the selection after some
/// matches, so it has to be applied again with set_tactic lineup). One small read, made only when a match is near.
/// </summary>
public static class LineupWarnings
{
    public const int Size = 11;

    /// <summary>The match is today or tomorrow: the only time the check is worth its read.</summary>
    public static bool IsNear(DateOnly? today, DateOnly? matchDate)
    {
        return today is { } now && matchDate is { } match && match.DayNumber - now.DayNumber is >= 0 and <= 1;
    }

    /// <summary>Reads the selection and words the warning; null when it is complete or couldn't be read (no false alarm).</summary>
    public static async Task<string?> CheckAsync(
        ILineupGameClient? client, DateOnly? today, DateOnly? matchDate, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (client is null || !IsNear(today, matchDate))
        {
            return null;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);

        try
        {
            return Describe(await client.CountSelectedAsync(limit.Token), today!.Value, matchDate!.Value);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    public static string? Describe(int? selected, DateOnly today, DateOnly matchDate)
    {
        if (selected is null or >= Size)
        {
            return null;
        }

        var when = matchDate == today ? $"today ({matchDate:yyyy-MM-dd})" : $"tomorrow ({matchDate:yyyy-MM-dd})";
        var what = selected == 0
            ? "has NO starting eleven selected (the game clears the selection after some matches)"
            : $"has only {selected} of {Size} starting places filled";

        return $"The next match, {when}, {what}. Apply the lineup again before the match with set_tactic (lineup), " +
               "and read it back with get_tactics; the game may not let the user's team play with an empty selection.";
    }
}
