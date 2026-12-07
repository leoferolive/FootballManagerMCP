namespace FootballManager.Domain.Transfers;

/// <summary>A squad player's transfer and loan status as the game holds them now.</summary>
public record PlayerTransferStatuses(TransferStatusInfo? Transfer, TransferStatusInfo? Loan);
