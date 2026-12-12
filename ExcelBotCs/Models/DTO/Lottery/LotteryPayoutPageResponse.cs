namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     One keyset page of the payouts table. <see cref="PendingCount" /> is the collection-wide number the Overview
///     shows, not the page's. <see cref="NextCursor" /> is absent on the last page.
/// </summary>
public sealed record LotteryPayoutPageResponse(
    IReadOnlyList<LotteryPayoutDto> Items,
    string? NextCursor,
    int PendingCount);
