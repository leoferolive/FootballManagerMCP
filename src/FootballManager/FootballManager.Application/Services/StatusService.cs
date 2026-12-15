using FootballManager.Application.Interfaces;
using FootballManager.Application.Status;
using FootballManager.Application.Targets;
using FootballManager.Domain.Status;

namespace FootballManager.Application.Services;

public interface IStatusService
{
    /// <summary>Where the game and the bridge stand. Never fails: what can't be read is left out, with a warning.</summary>
    Task<GameStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The status for when another request is using the game: nothing is read, and changes are refused for now. The
    /// status doesn't wait its turn, as it could wait on a request stuck on a game that doesn't answer.
    /// </summary>
    GameStatus BusyStatus();

    /// <summary>
    /// The full compatibility report: the game's version against the tested ones, and each id MCPFM sends checked against
    /// the game's own names, asking the game again instead of using what was resolved before. Never fails because of the
    /// game.
    /// </summary>
    Task<CompatibilityReport> GetCompatibilityAsync(CancellationToken cancellationToken = default);
}

public class StatusService(
    IStatusGameClient gameClient, IGameIdsClient idsClient, KnownGameVersions knownVersions, ILineupGameClient? lineupClient = null,
    IGameTargets? targets = null, RequestTarget? requestTarget = null) : IStatusService
{
    // The status is called often: the selection is read (one small list read) only with a match today or tomorrow and the
    // game idle, and it gives up quickly (an unanswered read says nothing).
    private static readonly TimeSpan LineupTimeout = TimeSpan.FromSeconds(3);

    public GameStatus BusyStatus()
    {
        return new GameStatus
        {
            Writes = Refused("Another request to the game is in progress."),
            Warnings = ["Another request to the game is in progress; try again shortly."]
        };
    }

    public async Task<GameStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var readings = await gameClient.ReadAsync(cancellationToken);
        var warnings = new List<string>();

        if (readings.Plugin.Reachable is not true)
        {
            warnings.Add("The plugin isn't answering: is Football Manager running with the MCPFM plugin installed?");
        }

        var loaded = readings.Save is { Loaded: true, Loading: false };

        if (readings.Plugin.Reachable is true)
        {
            warnings.AddRange(SaveWarnings(readings));
        }

        var target = await TargetOfAsync(warnings, cancellationToken);
        var compatibility = CompatibilityOf(readings, warnings);

        if (compatibility is not null)
        {
            ApplyIds(compatibility, await CheckIdsAsync(refresh: false, warnings, cancellationToken), warnings);
        }

        // A settings typo leaves the user's build unknown; saying so lets the model explain why.
        if (knownVersions.Problems.Count > 0)
        {
            warnings.Add($"KnownGameVersions configuration problems: {string.Join(" ", knownVersions.Problems)}");
        }

        if (readings.Unanswered.Count > 0)
        {
            warnings.Add($"The game didn't answer in time: {string.Join(", ", readings.Unanswered)}.");
        }

        if (readings.TeamWarning is not null)
        {
            warnings.Add(readings.TeamWarning);
        }

        if (loaded && readings.Team is not null && readings.LiveMatch is false && !IsBusy(readings.ContinueState)
            && await LineupWarnings.CheckAsync(lineupClient, readings.Date, readings.NextMatchDate, LineupTimeout, cancellationToken) is { } lineupWarning)
        {
            warnings.Add(lineupWarning);
        }

        return new GameStatus
        {
            Plugin = readings.Plugin,
            Game = readings.Game,
            Save = readings.Save,
            // Without a save there's no career to read: the game answers nothing sensible.
            Career = loaded ? new CareerStatus { Date = readings.Date, Team = readings.Team } : null,
            Flow = loaded ? new FlowStatus { ContinueState = readings.ContinueState, LiveMatch = readings.LiveMatch, MatchPeriod = readings.MatchPeriod, MatchTime = readings.MatchTime } : null,
            Writes = WritesOf(readings, loaded),
            Compatibility = compatibility,
            Target = target,
            Warnings = warnings
        };
    }

    // With several targets: which one was read, and the rule's state; a conflict is a warning too. Not at all with the single bridge.
    private async Task<Domain.Targets.TargetInfo?> TargetOfAsync(List<string> warnings, CancellationToken cancellationToken)
    {
        if (targets is not { IsMultiTarget: true })
        {
            return null;
        }

        var overview = await targets.GetAsync(cancellationToken);

        if (overview.Warning is not null)
        {
            warnings.Insert(0, overview.Warning);
        }
        else if (overview.Active is null)
        {
            warnings.Insert(0, "Nenhum jogo conectado em nenhum dos alvos (" + string.Join(", ", targets.Names) + ").");
        }

        return new Domain.Targets.TargetInfo
        {
            Name = requestTarget?.Name,
            Active = overview.Active,
            Conflict = overview.Conflict,
            Connected = overview.Targets.Where(target => target.Connected).Select(target => target.Name).ToList()
        };
    }

    // Busy or in the match itself: no point reading the selection then.
    private static bool IsBusy(string? state)
    {
        return state is "Processing" or "Saving" or "NeedHumanManagerAndSaving" || state is { } flow && ContinueRules.MatchFlowStates.Contains(flow);
    }

    public async Task<CompatibilityReport> GetCompatibilityAsync(CancellationToken cancellationToken = default)
    {
        var readings = await gameClient.ReadAsync(cancellationToken);
        var warnings = new List<string>();

        if (readings.Plugin.Reachable is not true)
        {
            warnings.Add("The plugin isn't answering: is Football Manager running with the MCPFM plugin installed?");
        }

        var compatibility = CompatibilityOf(readings, warnings);
        var ids = readings.Plugin.Reachable is true ? await CheckIdsAsync(refresh: true, warnings, cancellationToken) : null;

        if (compatibility is not null)
        {
            ApplyIds(compatibility, ids, warnings);
        }

        return new CompatibilityReport
        {
            Game = readings.Game,
            PluginVersion = readings.Plugin.Version,
            Compatibility = compatibility,
            TestedVersions = knownVersions.All
                .OrderBy(known => known.Version, StringComparer.Ordinal)
                .Select(known => new KnownVersionInfo
                {
                    Version = known.Version,
                    ReadsTested = known.ReadsTested,
                    WritesTested = known.WritesTested,
                    Note = known.Note
                })
                .ToList(),
            Ids = ids,
            Warnings = warnings
        };
    }

    // The status never fails because of the game: whatever goes wrong with the ids leaves them out, with a warning.
    private async Task<IdReport?> CheckIdsAsync(bool refresh, List<string> warnings, CancellationToken cancellationToken)
    {
        try
        {
            return await idsClient.CheckAsync(refresh, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            warnings.Add($"The ids MCPFM sends couldn't be checked against the game's names ({exception.Message}).");
            return null;
        }
    }

    // What the game's own names say about the ids MCPFM sends: only a summary here (the report has each one).
    private static void ApplyIds(CompatibilityStatus compatibility, IdReport? ids, List<string> warnings)
    {
        if (ids is null)
        {
            return;
        }

        compatibility.Ids = ids.Summary;
        compatibility.IdProblems = ids.Checks
            .Where(check => check.State is IdState.Different or IdState.NotFound or IdState.NotChecked)
            .Select(check => $"{check.Name}: {check.State}")
            .ToList();

        if (ids.Summary == "divergent")
        {
            warnings.Add("The game numbers some ids differently from what MCPFM was written for (compatibility.idProblems): "
                         + "the game's numbers are used, but tell the user before applying changes.");
        }
        else if (ids.Summary == "unverified")
        {
            warnings.Add("Some ids MCPFM sends couldn't be checked against the game's names (compatibility.idProblems).");
        }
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

    private CompatibilityStatus? CompatibilityOf(GameReadings readings, List<string> warnings)
    {
        if (readings.Plugin.Reachable is not true)
        {
            return null;
        }

        var version = readings.Game?.Version;

        if (version is null)
        {
            warnings.Add("The game's version couldn't be read, so what has been tested on it is unknown.");

            return new CompatibilityStatus { GameVersionKnown = false, Note = "version unreadable" };
        }

        var known = knownVersions.Find(version);

        if (known is null)
        {
            warnings.Add($"Game version {version} isn't one MCPFM has been tried on: reads and changes may misbehave.");

            return new CompatibilityStatus
            {
                GameVersionKnown = false,
                Note = $"{version}: not tried yet."
            };
        }

        if (!known.ReadsTested)
        {
            warnings.Add("Reads haven't been tested on this game version: answers may be wrong.");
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

    // Whether a change would go through is the plugin's own verdict (its /write-check, the rule its write guard applies:
    // the Continue state's allow-list, no match, a save loaded), so there's one rule and this only relays it. Without
    // the plugin's answer (a plugin built before the endpoint, or a game too busy to answer) changes are reported
    // refused: the status fails closed, as the guard does.
    private static WriteStatus WritesOf(GameReadings readings, bool loaded)
    {
        if (readings.Plugin.Reachable is not true)
        {
            return Refused("The game isn't answering.");
        }

        if (!loaded)
        {
            return Refused(readings.Save switch
            {
                null => "The save session couldn't be read.",
                { Loading: true } => "A save is loading.",
                _ => "No save is loaded."
            });
        }

        return readings.WriteCheck
               ?? Refused("The plugin didn't say in time whether changes would be accepted (the game may be busy), so they are reported refused.");
    }

    private static WriteStatus Refused(string reason)
    {
        return new WriteStatus { Allowed = false, Reason = reason };
    }
}
