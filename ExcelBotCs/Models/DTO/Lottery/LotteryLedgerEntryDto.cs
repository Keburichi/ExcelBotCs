using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>One append-only pot ledger row, as the admin ledger table shows it.</summary>
public sealed record LotteryLedgerEntryDto(
    string Id,
    LotteryRoundKey? RoundKey,
    LotteryPotLedgerType Type,
    string? CustomType,
    long Amount,
    string Reason,
    string? ActorDiscordId,
    long BalanceAfter,
    string IdempotencyKey,
    DateTime CreatedAtUtc);
