using System.Text.RegularExpressions;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Promises;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Promises;

namespace FootballManager.Infrastructure.Clients;

// Reads the promises the user's manager has made (one read of the active list, one of the completed list when asked for)
// and, when asked for, the squad's happiness in one squad read: what each player is unhappy about and the areas that
// aren't neutral. Nothing is changed.
internal sealed partial class PromisesBridgeClient(GameBridge bridge) : IPromisesGameClient
{
    public async Task<PromiseReport> GetPromisesAsync(bool includeCompleted, bool includeConcerns, CancellationToken cancellationToken = default)
    {
        var report = new PromiseReport();

        var active = await ReadListAsync(PromiseConstants.ActiveList, cancellationToken);
        report.Promises.AddRange(active.Items.Select(item => Promise(item.Values, true)));
        var unanswered = Unanswered(active.Items);

        if (includeCompleted)
        {
            var completed = await ReadListAsync(PromiseConstants.CompletedList, cancellationToken);
            report.Promises.AddRange(completed.Items.Select(item => Promise(item.Values, false)));
            unanswered += Unanswered(completed.Items);
        }

        if (unanswered > 0)
        {
            report.Warnings.Add($"The game left properties unanswered in {unanswered} promise(s): some values may be missing, not absent; ask again in a moment.");
        }

        if (includeConcerns)
        {
            try
            {
                report.Concerns = await ReadConcernsAsync(report.Warnings, cancellationToken);
                report.ConcernsRead = true;
            }
            catch (GameUnavailableException exception) when (!cancellationToken.IsCancellationRequested)
            {
                report.Warnings.Add($"The promises are listed, but the squad's concerns couldn't be read ({exception.Message}); ask again in a moment.");
            }
        }

        return report;
    }

    private Task<BridgeListDto<BridgePromiseDto>> ReadListAsync(string list, CancellationToken cancellationToken) =>
        bridge.GetListAsync<BridgePromiseDto>(
            BridgeQuery.FromHuman().List(list).WithHumanAndTeam().Props(PromiseConstants.Properties),
            cancellationToken,
            // A promise without a target leaves the target values pending: expected, not a problem.
            gapsExpected: true);

    // The paths the game didn't answer or rejected, other than the target values a promise without a target never has.
    private static int Unanswered(List<BridgeRecordDto<BridgePromiseDto>> items) =>
        items.Count(item => (item.Pending ?? []).Concat(item.Errors?.Keys ?? Enumerable.Empty<string>())
            .Any(path => path is not (PromiseConstants.TargetTitle or PromiseConstants.TargetProgress or PromiseConstants.TargetCurrent or PromiseConstants.TargetGoal)));

    private async Task<List<PlayerConcerns>> ReadConcernsAsync(List<string> warnings, CancellationToken cancellationToken)
    {
        var squad = await bridge.GetSquadAsync<BridgePlayerHappinessDto>(PromiseConstants.SquadProperties, cancellationToken);

        var unanswered = squad.Items.Count(item => (item.Pending ?? []).Concat(item.Errors?.Keys ?? Enumerable.Empty<string>())
            .Any(path => PromiseConstants.SquadProperties.Contains(path)));

        if (squad.Items.Count == 0)
        {
            warnings.Add("The game listed no squad players: it may be busy; the concerns are empty, not none; ask again in a moment.");
        }
        else if (unanswered > 0)
        {
            warnings.Add($"The game left happiness values unanswered for {unanswered} player(s): their concerns may be missing, not none; ask again in a moment.");
        }

        return squad.Items.Select(item => Concerns(item.Values)).Where(concerns => concerns.Reasons.Count > 0 || concerns.Areas.Count > 0).ToList();
    }

    private static Promise Promise(BridgePromiseDto dto, bool active)
    {
        return new Promise
        {
            Recipient = new PromiseRecipient { Id = dto.RecipientId, Name = dto.RecipientName, IsPlayer = dto.RecipientIsPlayer == true },
            Title = Text(dto.Title),
            Description = Text(dto.Description),
            StartDate = Text(dto.StartDate),
            EndDate = Text(dto.EndDate),
            DaysRemaining = dto.DaysRemaining,
            TimePassedPercent = dto.TimePassedPercent is { } percent ? Math.Round(percent, 1) : null,
            TimeLeft = Text(dto.TimeLeft),
            Status = Text(dto.Status),
            ProgressFlag = dto.ProgressFlag,
            StatusIcon = dto.StatusIcon,
            Active = active,
            Target = dto.HasTarget == true || !string.IsNullOrWhiteSpace(dto.TargetTitle)
                ? new PromiseTarget { Title = Text(dto.TargetTitle), Progress = Text(dto.TargetProgress), Current = dto.TargetCurrent, Goal = dto.TargetGoal }
                : null
        };
    }

    private static PlayerConcerns Concerns(BridgePlayerHappinessDto dto)
    {
        var areas = new List<HappinessArea>();
        Add(areas, "playingTime", dto.PlayingTime);
        Add(areas, "club", dto.Club);
        Add(areas, "management", dto.Management);
        Add(areas, "treatment", dto.Treatment);

        return new PlayerConcerns
        {
            Id = dto.Id,
            Name = dto.Name,
            Reasons = (dto.Negatives ?? []).Select(reason => Text(reason.Name)).OfType<string>().ToList(),
            Areas = areas
        };
    }

    // Only an area the game doesn't rate neutral (0) is a concern; its sentence comes with markup such as <b>.
    private static void Add(List<HappinessArea> areas, string area, BridgeHappinessAreaDto? dto)
    {
        if (dto is { Severity: { } severity and not 0 })
        {
            areas.Add(new HappinessArea { Area = area, Severity = severity, Description = Text(Markup().Replace(dto.Description ?? string.Empty, string.Empty)) });
        }
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Markup();
}
