namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>The prize pool card: every item plus the in-pool and awarded counts the pot summary shows.</summary>
public sealed record LotteryPrizePoolResponse(
    IReadOnlyList<PrizePoolItemDto> Items,
    int InPoolCount,
    int AwardedCount);
