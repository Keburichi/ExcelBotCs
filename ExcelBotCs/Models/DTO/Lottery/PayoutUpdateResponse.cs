using ExcelBotCs.Services.Lottery.Records;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     The payout update outcome. <see cref="Code" /> is one of the typed codes (<c>updated</c>, <c>unchanged</c>,
///     <c>not-found</c>, <c>invalid-status</c>, <c>invalid-transition</c>); <see cref="ReturnedPrizes" /> names the pool
///     items a forfeit handed back.
/// </summary>
public sealed record PayoutUpdateResponse(
    bool Success,
    LotteryCommandCode Code,
    string Message,
    LotteryPayoutDto? Payout,
    IReadOnlyList<string> ReturnedPrizes);
