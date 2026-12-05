using FootballManager.Application.Interfaces;
using FootballManager.Application.Status;
using FootballManager.Domain.Status;

namespace FootballManager.Application.Services;

public interface IStatusService
{
    /// <summary>Where the game and the bridge stand. Never fails: what can't be read is left out, with a warning.</summary>
    Task<GameStatus> GetStatusAsync(CancellationToken cancellationToken = default);
}

public class StatusService(IStatusGameClient gameClient) : IStatusService
{
    public async Task<GameStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var readings = await gameClient.ReadAsync(cancellationToken);
        var warnings = new List<string>();

        if (!readings.Plugin.Reachable)
        {
            warnings.Add("The plugin isn't answering: is Football Manager running with the MCPFM plugin installed?");
        }

        var loaded = readings.Save is { Loaded: true, Loading: false };

        if (readings.Plugin.Reachable)
        {
            warnings.AddRange(SaveWarnings(readings));
        }

        var compatibility = readings.Game?.Version is null ? null : CompatibilityOf(readings.Game.Version, warnings);

        if (readings.Unanswered.Count > 0)
        {
            warnings.Add($"The game didn't answer in time: {string.Join(", ", readings.Unanswered)}.");
        }

        return new GameStatus
        {
            Plugin = readings.Plugin,
            Game = readings.Game,
            Save = readings.Save,
            // Without a save there's no career to read: the game answers nothing sensible.
            Career = loaded ? new CareerStatus { Date = readings.Date, Team = readings.Team } : null,
            Flow = loaded ? new FlowStatus { ContinueState = readings.ContinueState, LiveMatch = readings.LiveMatch } : null,
            Writes = WritesOf(readings, loaded),
            Compatibility = compatibility,
            Warnings = warnings
        };
    }

    private static IEnumerable<string> SaveWarnings(GameReadings readings)
    {
        if (readings.Save is { Loading: true })
        {
            yield return "A save is loading: wait for it before reading or changing anything.";
        }
        else if (readings.Save is { Loaded: false })
        {
            yield return "No save is loaded: open a career save first.";
        }

        if (!string.IsNullOrWhiteSpace(readings.SaveWarning))
        {
            yield return readings.SaveWarning;
        }
    }

    private static CompatibilityStatus CompatibilityOf(string version, List<string> warnings)
    {
        var known = KnownGameVersions.Find(version);

        if (known is null)
        {
            warnings.Add($"Game version {version} isn't one MCPFM has been tried on: reads and changes may misbehave.");

            return new CompatibilityStatus
            {
                GameVersionKnown = false,
                Note = $"{version}: not tried yet."
            };
        }

        if (!known.WritesTested)
        {
            warnings.Add("Changes haven't been tested on this game version: tell the user before applying any.");
        }

        return new CompatibilityStatus
        {
            GameVersionKnown = true,
            ReadsTested = known.ReadsTested,
            WritesTested = known.WritesTested,
            Note = $"{version}: {known.Note}"
        };
    }

    // The plugin's WriteGuard refuses a change while a match is being played, and also when the game doesn't say
    // whether one is (it fails closed). This applies the same rule to the answers read here; the guard itself runs on
    // the game's main thread and only when a change is made, so it can't be asked without writing.
    private static WriteStatus WritesOf(GameReadings readings, bool loaded)
    {
        if (!readings.Plugin.Reachable)
        {
            return Refused("The game isn't answering.");
        }

        if (!loaded)
        {
            return Refused(readings.Save is { Loading: true } ? "A save is loading." : "No save is loaded.");
        }

        return readings.LiveMatch switch
        {
            true => Refused("A match is being played; changes are refused until it's over."),
            null => Refused("The game didn't say whether a match is being played, so a change would be refused."),
            false => new WriteStatus { Allowed = true }
        };
    }

    private static WriteStatus Refused(string reason)
    {
        return new WriteStatus { Allowed = false, Reason = reason };
    }
}
