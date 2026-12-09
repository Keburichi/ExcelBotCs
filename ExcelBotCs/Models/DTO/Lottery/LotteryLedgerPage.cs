namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>One keyset page of the ledger, newest first; <see cref="NextCursor" /> is absent on the last page.</summary>
public sealed record LotteryLedgerPage(
    IReadOnlyList<LotteryLedgerEntryDto> Items,
    string? NextCursor);
