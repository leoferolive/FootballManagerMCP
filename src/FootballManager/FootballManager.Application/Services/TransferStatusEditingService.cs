using FluentResults;
using Microsoft.Extensions.Logging;

using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Transfers;

namespace FootballManager.Application.Services;

public interface ITransferStatusEditingService
{
    /// <summary>
    /// Lists or unlists squad players for transfer and/or loan through each player's own menu in the game ("Set
    /// transfer status"), as the user would one by one. Only when <paramref name="apply"/> is set. The asking price and
    /// the game's offer options (which can accept offers by themselves) are not touched.
    /// </summary>
    /// <param name="expectedPlayers">Needed to apply without a plan token: how many players the dry run listed.</param>
    /// <param name="planMatches">The planned players (ids and actions) against the dry run's; when not, nothing is sent.</param>
    Task<Result<TransferStatusChanges>> SetAsync(
        IReadOnlyList<int> playerIds, TransferListing? transfer, LoanListing? loan, int? expectedPlayers, bool apply,
        CancellationToken cancellationToken = default, Func<IReadOnlyList<PlannedPlayer>, bool>? planMatches = null);
}

// Each player is read from his own menu (the game builds it for him and offers it only for the club's own players),
// checked against the structure the entries' positions were read on, and compared with where he stands now: a status
// he already has is left alone. A dry run says what would be sent; nothing is written without apply.
public class TransferStatusEditingService(IScoutingEditorGameClient editor, ILogger<TransferStatusEditingService>? logger = null)
    : ITransferStatusEditingService
{
    public const int MaxPlayers = 50;

    private const int StateChecks = 5;
    private static readonly TimeSpan StatePoll = TimeSpan.FromMilliseconds(300);

    private sealed record Step(List<int> Entry, bool IsLoan, int Category);

    private sealed record PlayerPlan(ScoutedPlayer Player, List<MenuEntry> Menu, List<Step> Steps, PlayerTransferStatuses Before);

    public async Task<Result<TransferStatusChanges>> SetAsync(
        IReadOnlyList<int> playerIds, TransferListing? transfer, LoanListing? loan, int? expectedPlayers, bool apply,
        CancellationToken cancellationToken = default, Func<IReadOnlyList<PlannedPlayer>, bool>? planMatches = null)
    {
        var ids = playerIds.Distinct().ToList();
        var errors = Check(ids, transfer, loan, expectedPlayers, apply);

        if (errors.Count > 0)
        {
            return Result.Fail<TransferStatusChanges>(errors);
        }

        try
        {
            await editor.EnsurePlayerMenuWritableAsync(cancellationToken);

            var found = await editor.FindPlayersAsync(ids, cancellationToken);
            var changes = new TransferStatusChanges
            {
                Applied = apply,
                Transfer = transfer,
                Loan = loan,
                NotFound = ids.Where(id => !found.ContainsKey(id)).ToList()
            };

            var plans = await PlayerMenus.AFewAtATimeAsync(
                ids.Where(found.ContainsKey).Select(id => found[id]), PlayerMenus.MenusAtOnce,
                player => PlanAsync(player, transfer, loan, cancellationToken), cancellationToken);

            var planned = new List<PlayerPlan>();

            foreach (var (player, plan, skip) in plans)
            {
                if (skip is not null)
                {
                    changes.Skipped.Add(PlayerMenus.Skip(player, skip));
                    continue;
                }

                var confirmations = plan!.Steps.Select(step => PlayerMenus.ConfirmationOf(plan.Menu, step.Entry)).ToList();

                if (confirmations.FirstOrDefault(c => c.IsWarning) is { IsWarning: true } warning)
                {
                    changes.Skipped.Add(PlayerMenus.Skip(player, $"the game warns against it: {warning.Text}"));
                    continue;
                }

                planned.Add(plan);
                changes.Players.Add(new TransferStatusChange
                {
                    PlayerId = player.Id,
                    PlayerName = player.Name,
                    Choices = plan.Steps.Select(step => PlayerMenus.Label(plan.Menu, step.Entry)).ToList(),
                    Confirmation = confirmations.Select(c => c.Text).FirstOrDefault(text => text is not null),
                    Before = plan.Before
                });
            }

            if (apply)
            {
                if (planMatches is not null
                    && !planMatches(planned.Select(item => new PlannedPlayer(item.Player.Id, PlayerMenuAction.SetTransferStatus)).ToList()))
                {
                    return Result.Fail<TransferStatusChanges>(new PlanChangedError(PlanChangedError.PlayersMessage));
                }

                if (expectedPlayers != planned.Count)
                {
                    return Result.Fail<TransferStatusChanges>(new ValidationError("expectedPlayers",
                        [$"The user agreed to {expectedPlayers} players, but {planned.Count} would be changed now. " +
                         "Nothing was sent: run the dry run again and show the user the new plan."]));
                }

                await SendAsync(changes, planned, cancellationToken);
            }

            return Result.Ok(changes);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<TransferStatusChanges>(new GameUnavailableError(exception.Message));
        }
        catch (GameRejectedException exception)
        {
            return Result.Fail<TransferStatusChanges>(new ValidationError("game", [exception.Message]));
        }
    }

    private static List<IError> Check(List<int> ids, TransferListing? transfer, LoanListing? loan, int? expectedPlayers, bool apply)
    {
        var errors = new List<IError>();

        if (ids.Count == 0)
        {
            errors.Add(new ValidationError("playerIds", ["List the players."]));
        }
        else if (ids.Count > MaxPlayers)
        {
            errors.Add(new ValidationError("playerIds", [$"At most {MaxPlayers} players at a time (asked: {ids.Count}); split them up."]));
        }

        if (transfer is null && loan is null)
        {
            errors.Add(new ValidationError("transferStatus", ["Say what to set: transferStatus, loanStatus, or both."]));
        }

        if (transfer is { } t && !Enum.IsDefined(t))
        {
            errors.Add(new ValidationError("transferStatus", [$"Unknown value {(int)t}; use a listed one."]));
        }

        if (loan is { } l && !Enum.IsDefined(l))
        {
            errors.Add(new ValidationError("loanStatus", [$"Unknown value {(int)l}; use a listed one."]));
        }

        if (apply && expectedPlayers is null)
        {
            errors.Add(new ValidationError("expectedPlayers",
                ["Applying needs expectedPlayers: the number of players the dry run listed, which the user agreed to."]));
        }

        return errors;
    }

    // The steps for the player, or why there are none.
    private async Task<(ScoutedPlayer Player, PlayerPlan? Plan, string? Skip)> PlanAsync(
        ScoutedPlayer player, TransferListing? transfer, LoanListing? loan, CancellationToken cancellationToken)
    {
        // The menu is null when the game doesn't offer the action for him.
        if (await editor.GetMenuAsync(player.Id, PlayerMenuAction.SetTransferStatus, cancellationToken) is not { } menu)
        {
            return (player, null, "the game doesn't offer to set his transfer status (he isn't one of the club's own players)");
        }

        if (!TransferStatusMenu.IsExpected(menu))
        {
            return (player, null, "the game's transfer status menu isn't the one this tool was written for; nothing is picked from it");
        }

        PlayerTransferStatuses now;

        try
        {
            now = await editor.GetTransferStatusesAsync(player.Id, cancellationToken);
        }
        catch (GameUnavailableException)
        {
            return (player, null, "the game didn't show his current transfer and loan status, so what to change isn't known");
        }

        if (now.Transfer is null || now.Loan is null)
        {
            return (player, null, "the game didn't show his current transfer and loan status, so what to change isn't known");
        }

        var steps = new List<Step>();

        if (transfer is { } listing && now.Transfer?.Category != TransferStatusMenu.CategoryOf(listing))
        {
            steps.Add(new Step(TransferStatusMenu.PathOf(listing), false, TransferStatusMenu.CategoryOf(listing)));
        }

        if (loan is { } loanListing && now.Loan?.Category != TransferStatusMenu.CategoryOf(loanListing))
        {
            steps.Add(new Step(TransferStatusMenu.PathOf(loanListing), true, TransferStatusMenu.CategoryOf(loanListing)));
        }

        if (steps.Count == 0)
        {
            return (player, null, "he already has the status asked for");
        }

        if (steps.FirstOrDefault(step => !PlayerMenus.Entry(menu, step.Entry).CanRun) is { } blocked)
        {
            return (player, null, $"the game won't take '{PlayerMenus.Label(menu, blocked.Entry)}' for him");
        }

        return (player, new PlayerPlan(player, menu, steps, now), null);
    }

    // One player at a time. The first refusal would likely come again for the rest: the run stops there and says so.
    private async Task SendAsync(TransferStatusChanges changes, List<PlayerPlan> planned, CancellationToken cancellationToken)
    {
        for (var i = 0; i < planned.Count; i++)
        {
            var plan = planned[i];
            var change = changes.Players[i];

            if (cancellationToken.IsCancellationRequested)
            {
                if (i == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                changes.Notes.Add($"The request was cancelled after {i} of {planned.Count} players; the rest weren't changed: " +
                                  "check their transfer status before trying again.");
                changes.NotSent = changes.Players.Count - i;
                changes.Players.RemoveRange(i, changes.Players.Count - i);
                break;
            }

            var sent = 0;
            Exception? stopped = null;

            try
            {
                foreach (var step in plan.Steps)
                {
                    // Whatever the menu holds, only the transfer and loan statuses are ever sent.
                    if (!TransferStatusMenu.IsAllowed(step.Entry))
                    {
                        throw new InvalidOperationException($"Menu entry {string.Join('.', step.Entry)} isn't one this tool may send.");
                    }

                    await editor.RunMenuEntryAsync(plan.Player.Id, PlayerMenuAction.SetTransferStatus, step.Entry, CancellationToken.None);
                    sent++;
                }

                change.Applied = true;
            }
            catch (Exception exception) when (exception is GameRejectedException or GameUnavailableException)
            {
                stopped = exception;
            }

            if (stopped is not null)
            {
                var refused = stopped is GameRejectedException;
                var later = changes.Players.Count - i - 1;
                var why = refused ? "refused it" : "stopped answering";
                changes.NotSent = later;

                if (sent == 0)
                {
                    changes.Notes.Add($"The game {why} for {plan.Player.Name}: {stopped.Message} The run stopped there; the {later} " +
                                      $"players after him weren't tried{(refused ? "" : $", and whether {plan.Player.Name} was changed isn't known")}.");
                    changes.Failed = refused ? 1 : 0;
                    changes.Unknown = refused ? 0 : 1;
                    changes.Players.RemoveRange(i, changes.Players.Count - i);
                    break;
                }

                // Some of his steps went through: he stays in the report, read back as the game shows him.
                change.Applied = true;
                change.Unconfirmed = true;
                changes.Notes.Add($"The game {why} for {plan.Player.Name} after {sent} of {plan.Steps.Count} of his changes: {stopped.Message} " +
                                  $"The run stopped there; the {later} players after him weren't tried. Check what he shows now.");
                changes.Players.RemoveRange(i + 1, later);
                await TryReadBackAsync(plan, change, changes);
                break;
            }

            try
            {
                change.After = await StatusesAfterAsync(plan, CancellationToken.None);

                if (!Reached(plan, change.After))
                {
                    // The entries are picked by position: a status that isn't the one asked for may mean a wrong entry went
                    // through, so the run doesn't go on to the next player.
                    var later = changes.Players.Count - i - 1;
                    change.Unconfirmed = true;
                    changes.NotSent = later;
                    changes.Notes.Add($"The game still shows {plan.Player.Name} with other statuses than asked after the change was sent: " +
                                      $"check them. The run stopped there; the {later} players after him weren't tried.");
                    changes.Players.RemoveRange(i + 1, later);
                    break;
                }
            }
            catch (GameUnavailableException exception)
            {
                var later = changes.Players.Count - i - 1;
                change.Unconfirmed = true;
                changes.Notes.Add($"The change was sent for {plan.Player.Name}, but the game stopped answering when reading back his " +
                                  $"statuses ({exception.Message}). The run stopped there; the {later} players after him weren't tried.");
                changes.NotSent = later;
                changes.Players.RemoveRange(i + 1, later);
                break;
            }
        }

        if (cancellationToken.IsCancellationRequested && changes.Counts.AnyWritten)
        {
            CancelledWrites.Log(logger, "set_transfer_status", changes.Summary,
                changes.Players.Where(p => p.Applied).Select(p => $"{p.PlayerName}: {string.Join("; ", p.Choices)}{(p.Unconfirmed ? " (unconfirmed)" : "")}"),
                changes.Notes);
        }
    }

    private async Task TryReadBackAsync(PlayerPlan plan, TransferStatusChange change, TransferStatusChanges changes)
    {
        try
        {
            change.After = await editor.GetTransferStatusesAsync(plan.Player.Id, CancellationToken.None);
        }
        catch (GameUnavailableException)
        {
            changes.Notes.Add($"{plan.Player.Name}'s statuses couldn't be read back.");
        }
    }

    private static bool Reached(PlayerPlan plan, PlayerTransferStatuses now)
    {
        return plan.Steps.All(step => (step.IsLoan ? now.Loan : now.Transfer)?.Category == step.Category);
    }

    // The statuses once the game shows the change, or as it last showed them.
    private async Task<PlayerTransferStatuses> StatusesAfterAsync(PlayerPlan plan, CancellationToken cancellationToken)
    {
        var now = plan.Before;

        for (var check = 0; check < StateChecks; check++)
        {
            now = await editor.GetTransferStatusesAsync(plan.Player.Id, cancellationToken);

            if (Reached(plan, now))
            {
                return now;
            }

            await Task.Delay(StatePoll, cancellationToken);
        }

        return now;
    }
}
