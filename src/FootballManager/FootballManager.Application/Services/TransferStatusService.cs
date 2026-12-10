using System.Globalization;
using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Transfers;

namespace FootballManager.Application.Services;

public interface ITransferStatusService
{
    /// <summary>
    /// The club's negotiations (offers received, interest, offers made) and the squad's listed players and contracts that end
    /// within <paramref name="expiringWithinMonths"/> months. Reads only.
    /// </summary>
    Task<Result<TransferStatusReport>> GetTransferStatusAsync(
        int expiringWithinMonths = TransferStatusService.DefaultExpiringMonths, CancellationToken cancellationToken = default);
}

public class TransferStatusService(ITransfersGameClient gameClient) : ITransferStatusService
{
    public const int DefaultExpiringMonths = 6;
    public const int MaxExpiringMonths = 120;

    public async Task<Result<TransferStatusReport>> GetTransferStatusAsync(
        int expiringWithinMonths = DefaultExpiringMonths, CancellationToken cancellationToken = default)
    {
        if (expiringWithinMonths is < 0 or > MaxExpiringMonths)
        {
            return Result.Fail<TransferStatusReport>(new ValidationError(
                "expiringWithinMonths", [$"Use a number of months from 0 to {MaxExpiringMonths}."]));
        }

        TransferSituation situation;

        try
        {
            situation = await gameClient.GetSituationAsync(cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<TransferStatusReport>(new GameUnavailableError(exception.Message));
        }

        var report = new TransferStatusReport
        {
            GameDate = situation.GameDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ExpiringWithinMonths = expiringWithinMonths,
            IncomingOffers = situation.IncomingOffers,
            Interests = situation.Interests,
            OutgoingOffers = situation.OutgoingOffers,
            Warnings = [.. situation.Warnings]
        };

        report.Listed = situation.Players
            .Where(p => IsListed(p.TransferStatus) || IsListed(p.LoanStatus))
            .Select(p => new ListedPlayer
            {
                PlayerId = p.Id,
                Name = p.Name,
                ListedForTransfer = IsListed(p.TransferStatus),
                ListedForLoan = IsListed(p.LoanStatus),
                TransferStatus = p.TransferStatus,
                LoanStatus = p.LoanStatus
            })
            .ToList();

        var unknown = situation.Players
            .SelectMany(p => new[] { p.TransferStatus, p.LoanStatus })
            .Select(status => status?.Category)
            .OfType<int>()
            .Where(category => category is not (TransferStatusInfo.ListedCategory or TransferStatusInfo.UndefinedCategory))
            .Distinct()
            .Order()
            .ToList();

        if (unknown.Count > 0)
        {
            report.Warnings.Add(
                $"A transfer status came with category {string.Join(", ", unknown)}, which is not verified (only 0 = listed and 2 = undefined were seen): "
                + "check its text and hint, which are the game's own words.");
        }

        if (situation.GameDate is not { } today)
        {
            report.Warnings.Add("The game's date wasn't read, so expiringContracts is left empty.");
        }
        else
        {
            report.ExpiringContracts = situation.Players
                .Select(p => (Player: p, Months: MonthsLeft(today, p.ContractEndDate)))
                .Where(pair => pair.Months is { } months && months <= expiringWithinMonths)
                .OrderBy(pair => pair.Months)
                .ThenBy(pair => pair.Player.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(pair => new ExpiringContract
                {
                    PlayerId = pair.Player.Id,
                    Name = pair.Player.Name,
                    EndDate = pair.Player.ContractEndDate!,
                    MonthsLeft = pair.Months!.Value,
                    CanBeOfferedContract = pair.Player.CanBeOfferedContract,
                    ActiveTransferOffersCount = pair.Player.ActiveTransferOffersCount,
                    Wage = pair.Player.Wage,
                    SquadStatus = pair.Player.SquadStatus,
                    RenewalAdvice = pair.Player.RenewalAdvice,
                    Bonuses = pair.Player.Bonuses,
                    Clauses = pair.Player.Clauses
                })
                .ToList();
        }

        return Result.Ok(report);
    }

    private static bool IsListed(TransferStatusInfo? status) => status?.Category == TransferStatusInfo.ListedCategory;

    // Whole months from the game's date to the contract's end; 0 when it ends within the month or has passed.
    internal static int? MonthsLeft(DateOnly today, string? endDate)
    {
        if (!DateOnly.TryParseExact(endDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
        {
            return null;
        }

        if (end <= today)
        {
            return 0;
        }

        var months = (end.Year - today.Year) * 12 + end.Month - today.Month;
        return end.Day < today.Day ? months - 1 : months;
    }
}
