using ExcelBotCs.Modules.Lottery;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>One append-only pot ledger row, as the admin ledger table shows it.</summary>
public sealed record LotteryLedgerEntryDto(
    string Id,
    string? RoundKey,
    LotteryPotLedgerType Type,
    long Amount,
    string Reason,
    string? ActorDiscordId,
    long BalanceAfter,
    string IdempotencyKey,
    DateTime CreatedAtUtc);
