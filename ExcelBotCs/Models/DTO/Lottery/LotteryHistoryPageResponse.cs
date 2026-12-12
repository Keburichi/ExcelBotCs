namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>One page of the winner timeline. <see cref="NextCursor" /> is absent on the last page.</summary>
public sealed record LotteryHistoryPageResponse(
    IReadOnlyList<LotteryHistoryItemDto> Items,
    string? NextCursor,
    LotteryHistoryTotalsDto Totals);
