namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>One page of the winner timeline. <see cref="NextCursor" /> is absent on the last page.</summary>
public sealed record LotteryHistoryPage(
    IReadOnlyList<LotteryHistoryItem> Items,
    string? NextCursor,
    LotteryHistoryTotals Totals);
