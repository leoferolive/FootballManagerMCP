using FluentResults;
using Microsoft.Extensions.Logging;

using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Training;

namespace FootballManager.Application.Services;

public interface ITrainingService
{
    /// <summary>This week's and next week's schedule, the session types, and each player's own training.</summary>
    /// <param name="includePositionOptions">Also reads the positions and in-possession roles players can train (about 24 KB each, so only on request).</param>
    Task<Result<TrainingOverview>> GetTrainingAsync(bool includePositionOptions = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Plans the changes against what the game offers each player and each session, and sends them only when
    /// <paramref name="apply"/> is set, reading each back afterwards.
    /// </summary>
    Task<Result<TrainingChanges>> SetTrainingAsync(TrainingEdits edits, bool apply, CancellationToken cancellationToken = default);
}

// A player's training changes through the dropdowns of his individual training screen, a session through its card in
// the training calendar. Both take only what the game offers there, which the plan checks first; nothing is written
// without apply. Once sent, every change is read back from the game.
public class TrainingService(ITrainingGameClient gameClient, ILogger<TrainingService>? logger = null) : ITrainingService
{
    public const int MaxPlayers = 50;

    // Three a day across the two weeks the calendar reads.
    public const int MaxSessions = 42;

    public const int SessionsPerDay = 3;

    // The game's ids for no additional focus, and for leaving the intensity to the game. Intensities run up to double
    // (2); the ids above are rest periods, which the game then shows as the days left rather than the period picked.
    public const long NoFocus = -1;
    public const long AutomaticIntensity = -1;

    // The game's id for no out-of-possession role (the "---" row of the dropdown).
    public const long NoOutOfPossessionRole = 50;

    public const string Match = "match";
    private const string GoalkeeperCode = "GK";
    public const long HighestIntensity = 2;

    // The game shows a change a frame or more after it's sent.
    private const int ReadBacks = 3;
    private static readonly TimeSpan ReadBackPause = TimeSpan.FromMilliseconds(300);

    public async Task<Result<TrainingOverview>> GetTrainingAsync(bool includePositionOptions = false, CancellationToken cancellationToken = default)
    {
        try
        {
            var training = await gameClient.GetTrainingAsync(cancellationToken);

            if (includePositionOptions)
            {
                // One list for the outfield players and one for the keepers: a position offers the same roles to all of a kind.
                var outfield = training.Players.FirstOrDefault(player => player.Position != GoalkeeperCode);
                var keeper = training.Players.FirstOrDefault(player => player.Position == GoalkeeperCode);
                training.PositionOptions = outfield is null ? null : await gameClient.GetPositionChoicesAsync(outfield.PlayerId, cancellationToken);
                training.GoalkeeperPositionOptions = keeper is null ? null : await gameClient.GetPositionChoicesAsync(keeper.PlayerId, cancellationToken);
            }

            return Result.Ok(training);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<TrainingOverview>(new GameUnavailableError(exception.Message));
        }
    }

    public async Task<Result<TrainingChanges>> SetTrainingAsync(TrainingEdits edits, bool apply, CancellationToken cancellationToken = default)
    {
        var errors = Check(edits);

        if (errors.Count > 0)
        {
            return Result.Fail<TrainingChanges>(errors);
        }

        try
        {
            // A dry run asks too: a plan whose ids the game lacks would promise what applying refuses.
            await gameClient.EnsureWritableAsync(cancellationToken);

            var training = await gameClient.GetTrainingAsync(cancellationToken);
            var changes = new TrainingChanges { Applied = apply };
            var choices = new Dictionary<int, List<PositionChoice>>();

            foreach (var edit in edits.Players.Where(edit => edit.Position is not null && !IsMatch(edit.Position) || edit.Role is not null))
            {
                if (training.Players.Any(player => player.PlayerId == edit.PlayerId))
                {
                    choices[edit.PlayerId] = await gameClient.GetPositionChoicesAsync(edit.PlayerId, cancellationToken);
                }
            }

            errors = Plan(edits, training, changes, choices);

            if (errors.Count > 0)
            {
                return Result.Fail<TrainingChanges>(errors);
            }

            if (apply)
            {
                var (sent, total) = await SendAsync(changes, cancellationToken);

                // Cancelled once writing has begun: no read back to wait for, report what was sent.
                if (!cancellationToken.IsCancellationRequested)
                {
                    try
                    {
                        await ReadBackAsync(changes, cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && sent > 0)
                    {
                        changes.Notes.Add(sent == total
                            ? $"The request was cancelled: all {total} changes were sent; the confirmation read was cancelled, " +
                              "so check get_training."
                            : $"The request was cancelled: {sent} of {total} changes were sent; the confirmation read was " +
                              "cancelled, so check get_training.");
                    }
                }

                if (cancellationToken.IsCancellationRequested && changes.Counts.AnyWritten)
                {
                    CancelledWrites.Log(logger, "set_training", changes.Summary, [$"{sent} of {total} changes sent"], changes.Notes);
                }
            }

            return Result.Ok(changes);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<TrainingChanges>(new GameUnavailableError(exception.Message));
        }
    }

    // What can be told without the game.
    internal static List<IError> Check(TrainingEdits edits)
    {
        var errors = new List<IError>();

        if (edits.Players.Count == 0 && edits.Sessions.Count == 0)
        {
            errors.Add(new ValidationError("edits", ["Give at least one player or session to change."]));
        }

        if (edits.Players.Count > MaxPlayers)
        {
            errors.Add(new ValidationError("players", [$"At most {MaxPlayers} players at a time."]));
        }

        if (edits.Sessions.Count > MaxSessions)
        {
            errors.Add(new ValidationError("sessions", [$"At most {MaxSessions} sessions at a time."]));
        }

        var players = edits.Players.GroupBy(player => player.PlayerId).Where(group => group.Count() > 1).Select(group => group.Key).ToList();

        if (players.Count > 0)
        {
            errors.Add(new ValidationError("players", [$"Each player once: {string.Join(", ", players)} come more than once."]));
        }

        foreach (var player in edits.Players.Where(player => player.Focus is null && player.Intensity is null && player.OutOfPossessionRole is null
                                                             && player.Position is null && player.Role is null))
        {
            errors.Add(new ValidationError("players", [$"Player {player.PlayerId}: give a focus, an intensity, a position, a role, an out-of-possession role or more of them."]));
        }

        foreach (var player in edits.Players.Where(player => IsMatch(player.Position) && player.Role is not null))
        {
            errors.Add(new ValidationError("players", [$"Player {player.PlayerId}: \"match\" is the position and role he plays in matches; give no role with it."]));
        }

        foreach (var session in edits.Sessions.Where(session => session.Slot is < 0 or >= SessionsPerDay))
        {
            errors.Add(new ValidationError("sessions", [$"{session.Date}: a day's sessions are slots 0 to {SessionsPerDay - 1}, not {session.Slot}."]));
        }

        var sessions = edits.Sessions.GroupBy(session => (session.Date, session.Slot)).Where(group => group.Count() > 1).Select(group => group.Key).ToList();

        if (sessions.Count > 0)
        {
            errors.Add(new ValidationError("sessions",
                [$"Each session once: {string.Join(", ", sessions.Select(session => $"{session.Date} slot {session.Slot}"))} come more than once."]));
        }

        return errors;
    }

    // Each change against what the game offers now; a change to what's already set is left out with a note.
    internal static List<IError> Plan(TrainingEdits edits, TrainingOverview training, TrainingChanges changes,
        IReadOnlyDictionary<int, List<PositionChoice>>? positionChoices = null)
    {
        var errors = new List<IError>();
        var focuses = training.FocusOptions.ToDictionary(option => option.Id);
        var intensities = training.IntensityOptions.ToDictionary(option => option.Id);
        var roles = training.OutOfPossessionRoleOptions.ToDictionary(option => option.Id);

        foreach (var edit in edits.Players)
        {
            var player = training.Players.FirstOrDefault(p => p.PlayerId == edit.PlayerId);

            if (player is null)
            {
                errors.Add(new ValidationError("players", [$"No player of the training squad has id {edit.PlayerId} (see get_training)."]));
                continue;
            }

            var change = new PlayerTrainingChange { PlayerId = player.PlayerId, Name = player.Name };

            if (edit.Focus is { } focus)
            {
                if (!player.CanEditFocus)
                {
                    errors.Add(new ValidationError("players", [$"{player.Name}'s focus is set by the staff; the user can take his training back in the game."]));
                }
                else if (!player.FocusChoices.Contains(focus) || !focuses.TryGetValue(focus, out var option))
                {
                    errors.Add(new ValidationError("players", [$"{player.Name} can't take focus {focus}; his choices are {string.Join(", ", player.FocusChoices)}."]));
                }
                else if (player.Focus?.Id == focus || (player.Focus is null && focus == NoFocus))
                {
                    changes.Notes.Add($"{player.Name} already has that focus ({option.Name}).");
                }
                else
                {
                    change.Focus = new OptionChange { From = player.Focus, To = option };
                }
            }

            if (edit.Intensity is { } intensity)
            {
                if (!player.CanEditIntensity)
                {
                    errors.Add(new ValidationError("players", [$"{player.Name}'s intensity is set by the medical staff while he's injured."]));
                }
                else if (!player.IntensityChoices.Contains(intensity) || !intensities.TryGetValue(intensity, out var option))
                {
                    errors.Add(new ValidationError("players", [$"{player.Name} can't take intensity {intensity}; his choices are {string.Join(", ", player.IntensityChoices)}."]));
                }
                else if (intensity == AutomaticIntensity ? player.IntensityIsAutomatic : player.Intensity?.Id == intensity && !player.IntensityIsAutomatic)
                {
                    changes.Notes.Add($"{player.Name} already trains at that intensity ({option.Name}).");
                }
                else
                {
                    change.Intensity = new OptionChange { From = player.Intensity, To = option };
                }
            }

            if (edit.Position is not null || edit.Role is not null)
            {
                PlanPosition(edit, player, positionChoices?.GetValueOrDefault(player.PlayerId) ?? [], change, changes, errors);
            }

            if (edit.OutOfPossessionRole is { } role)
            {
                var now = player.OutOfPossessionRoleId ?? NoOutOfPossessionRole;

                if (!player.CanEditOutOfPossessionRole)
                {
                    errors.Add(new ValidationError("players", [$"{player.Name}'s out-of-possession role is set by the staff; the user can take his training back in the game."]));
                }
                else if (!player.OutOfPossessionRoleChoices.Contains(role) || !roles.TryGetValue(role, out var option))
                {
                    errors.Add(new ValidationError("players", [$"{player.Name} can't train out-of-possession role {role}; his choices are {string.Join(", ", player.OutOfPossessionRoleChoices)}."]));
                }
                else if (now == role)
                {
                    changes.Notes.Add($"{player.Name} already trains that out-of-possession role ({option.Name}).");
                }
                else
                {
                    change.OutOfPossessionRole = new OptionChange
                    {
                        From = roles.TryGetValue(now, out var from) ? from : new TrainingOption { Id = now, Name = player.OutOfPossessionRole ?? "---" },
                        To = option
                    };
                }
            }

            if (change.Focus is not null || change.Intensity is not null || change.OutOfPossessionRole is not null
                || change.PositionRole is not null)
            {
                changes.Players.Add(change);
            }
        }

        var types = training.SessionTypes.SelectMany(category => category.Sessions).ToDictionary(option => option.Id);

        foreach (var edit in edits.Sessions)
        {
            var week = training.Weeks.FirstOrDefault(w => w.Days.Any(day => day.Date == edit.Date));
            var current = week?.Days.First(day => day.Date == edit.Date).Sessions.FirstOrDefault(session => session.Slot == edit.Slot);

            if (week is null || current is null)
            {
                errors.Add(new ValidationError("sessions", [$"{edit.Date} slot {edit.Slot} isn't a session of this week or the next (see get_training)."]));
                continue;
            }

            if (!current.CanEdit)
            {
                errors.Add(new ValidationError("sessions", [$"{edit.Date} slot {edit.Slot} ({current.Name}) can't be changed."]));
                continue;
            }

            if (!types.TryGetValue(edit.Session, out var option))
            {
                errors.Add(new ValidationError("sessions", [$"There's no session {edit.Session} (see sessionTypes in get_training)."]));
                continue;
            }

            if (current.Type == edit.Session)
            {
                changes.Notes.Add($"{edit.Date} slot {edit.Slot} is already {option.Name}.");
                continue;
            }

            changes.Sessions.Add(new SessionChange
            {
                Date = edit.Date,
                Slot = edit.Slot,
                Change = new OptionChange { From = new TrainingOption { Id = current.Type, Name = current.Name }, To = option }
            });
        }

        return errors;
    }

    private static bool IsMatch(string? position)
    {
        return string.Equals(position?.Trim(), Match, StringComparison.OrdinalIgnoreCase);
    }

    // A position and role are one choice of the game's dropdown: "match", or a role of a position it offers this player.
    private static void PlanPosition(PlayerTrainingEdit edit, PlayerTraining player, List<PositionChoice> choices,
        PlayerTrainingChange change, TrainingChanges changes, List<IError> errors)
    {
        if (!player.CanEditPosition)
        {
            errors.Add(new ValidationError("players", [$"{player.Name}'s training position is set by the staff; the user can take his training back in the game."]));
            return;
        }

        if (IsMatch(edit.Position))
        {
            if (player.FollowsMatchRole)
            {
                changes.Notes.Add($"{player.Name} already trains the position and role he plays in matches.");
            }
            else
            {
                change.PositionRole = new OptionChange
                {
                    From = new TrainingOption { Name = $"{player.Position}: {player.RoleName}" },
                    To = new TrainingOption { Name = Match }
                };
                change.TargetPosition = Match;
            }

            return;
        }

        var position = edit.Position?.Trim() ?? player.Position;
        var choice = choices.FirstOrDefault(c => string.Equals(c.Position, position, StringComparison.OrdinalIgnoreCase));

        if (edit.Role is null)
        {
            errors.Add(new ValidationError("players", [$"{player.Name}: give the role to train in {position} (or position \"match\")."]));
        }
        else if (choice is null)
        {
            errors.Add(new ValidationError("players", [$"{player.Name} can't train in {position}; his positions are {string.Join(", ", choices.Select(c => c.Position))}."]));
        }
        else if (choice.Roles.FirstOrDefault(role => string.Equals(role.Key, edit.Role?.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } target)
        {
            errors.Add(new ValidationError("players", [$"{player.Name} can't train as {edit.Role} in {position}; its roles are {string.Join(", ", choice.Roles.Select(role => role.Key))}."]));
        }
        else if (!player.FollowsMatchRole && player.Position == choice.Position && player.RoleKey == target.Key)
        {
            changes.Notes.Add($"{player.Name} already trains that position and role ({choice.Position}: {target.Label}).");
        }
        else
        {
            change.PositionRole = new OptionChange
            {
                From = new TrainingOption { Name = player.FollowsMatchRole ? Match : $"{player.Position}: {player.RoleName}" },
                To = new TrainingOption { Name = $"{choice.Position}: {target.Label}" }
            };
            change.TargetPosition = choice.Position;
            change.TargetRole = target.Key;
        }
    }

    // One change at a time; the first the game refuses or doesn't answer stops the rest, which the read back then shows.
    // A cancelled request stops between changes too: the one being sent finishes (the game bounds it with its own
    // timeout, 60 s by default; the API's one-request lock can stay held ~65 s after a cancel), so no property is left half written. Cancelled before the first, it just cancels.
    private async Task<(int Sent, int Total)> SendAsync(TrainingChanges changes, CancellationToken cancellationToken)
    {
        var sends = new List<(string What, OptionChange Change, Func<Task> Send)>();

        foreach (var player in changes.Players)
        {
            if (player.Focus?.To is { } focus)
            {
                sends.Add(($"{player.Name}'s focus", player.Focus, () => gameClient.SetFocusAsync(player.PlayerId, focus.Id, CancellationToken.None)));
            }

            if (player.PositionRole is { } positionRole)
            {
                sends.Add(($"{player.Name}'s training position", positionRole,
                    () => gameClient.SetPositionAsync(player.PlayerId, player.TargetPosition!, player.TargetRole, CancellationToken.None)));
            }

            if (player.OutOfPossessionRole?.To is { } role)
            {
                sends.Add(($"{player.Name}'s out-of-possession role", player.OutOfPossessionRole,
                    () => gameClient.SetOutOfPossessionRoleAsync(player.PlayerId, role.Id, CancellationToken.None)));
            }

            if (player.Intensity?.To is { } intensity)
            {
                sends.Add(($"{player.Name}'s intensity", player.Intensity, () => gameClient.SetIntensityAsync(player.PlayerId, intensity.Id, CancellationToken.None)));
            }
        }

        foreach (var session in changes.Sessions)
        {
            sends.Add(($"{session.Date} slot {session.Slot}", session.Change, () => gameClient.SetSessionAsync(
                session.Date, session.Slot, (int)session.Change.From!.Id, (int)session.Change.To!.Id, CancellationToken.None)));
        }

        var sent = 0;

        foreach (var (what, change, send) in sends)
        {
            if (sent == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
            else if (cancellationToken.IsCancellationRequested)
            {
                changes.Notes.Add($"The request was cancelled after {sent} of {sends.Count} changes were sent; the rest weren't: " +
                                  "check get_training before trying again.");
                return (sent, sends.Count);
            }

            try
            {
                await send();
                change.Sent = true;
                sent++;
            }
            catch (Exception exception) when (exception is GameRejectedException or GameUnavailableException)
            {
                change.Refused = exception is GameRejectedException;
                change.Unanswered = exception is GameUnavailableException;
                changes.Notes.Add($"The game didn't take {what} ({exception.Message}); nothing after it was sent.");
                return (sent, sends.Count);
            }
        }

        return (sent, sends.Count);
    }

    private async Task ReadBackAsync(TrainingChanges changes, CancellationToken cancellationToken)
    {
        for (var read = 0; read < ReadBacks; read++)
        {
            if (read > 0)
            {
                await Task.Delay(ReadBackPause, cancellationToken);
            }

            TrainingOverview training;

            try
            {
                training = await gameClient.GetTrainingAsync(cancellationToken);
            }
            catch (GameUnavailableException exception)
            {
                // Sent but never seen: whether they took isn't known. (A cancelled read is another matter: the client
                // gave up on the answer, and what was sent counts as done.)
                foreach (var change in changes.Changes().Where(change => change.Sent && change.Done is null))
                {
                    change.Unconfirmed = true;
                }

                changes.Notes.Add($"The changes couldn't be read back ({exception.Message}): check them with get_training.");
                return;
            }

            if (ReadBack(changes, training))
            {
                return;
            }
        }
    }

    // Marks each change done or not from the game's current state; true when all are done.
    internal static bool ReadBack(TrainingChanges changes, TrainingOverview training)
    {
        foreach (var change in changes.Players)
        {
            var player = training.Players.FirstOrDefault(p => p.PlayerId == change.PlayerId);

            if (change.Focus is { } focus)
            {
                focus.Done = (player?.Focus?.Id ?? NoFocus) == focus.To?.Id;
            }

            if (change.PositionRole is { } positionRole)
            {
                positionRole.Done = change.TargetPosition == Match
                    ? player?.FollowsMatchRole == true
                    : player is { FollowsMatchRole: false } && player.Position == change.TargetPosition && player.RoleKey == change.TargetRole;
            }

            if (change.OutOfPossessionRole is { } role)
            {
                role.Done = (player?.OutOfPossessionRoleId ?? NoOutOfPossessionRole) == role.To?.Id;
            }

            if (change.Intensity is { } intensity)
            {
                var now = player?.Intensity?.Id;
                intensity.Done = intensity.To?.Id switch
                {
                    AutomaticIntensity => player?.IntensityIsAutomatic == true,
                    > HighestIntensity => player?.RestDays > 0,
                    var to => player is { IntensityIsAutomatic: false } && now == to
                };
            }
        }

        foreach (var change in changes.Sessions)
        {
            var session = training.Weeks.SelectMany(week => week.Days).FirstOrDefault(day => day.Date == change.Date)?
                .Sessions.FirstOrDefault(s => s.Slot == change.Slot);
            change.Change.Done = session?.Type == change.Change.To?.Id;
        }

        return changes.Players.All(p => p.Focus?.Done != false && p.Intensity?.Done != false && p.OutOfPossessionRole?.Done != false && p.PositionRole?.Done != false)
               && changes.Sessions.All(s => s.Change.Done == true);
    }
}
