using ExcelBotCs.Services.Lottery.Records;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     The prize mutation outcome. <see cref="Code" /> is a typed code (<c>created</c>, <c>removed</c>,
///     <c>assigned</c>, <c>not-found</c>, <c>invalid</c>, <c>duplicate</c>, <c>awarded</c>,
///     <c>invalid-transition</c>). <see cref="Winner" /> is the winner after an assignment, so the payout row updates
///     in place.
/// </summary>
public sealed record PrizeResponse(
    bool Success,
    LotteryCommandCode Code,
    string Message,
    PrizePoolItemDto? Prize,
    LotteryPayoutDto? Winner,
    IReadOnlyList<LotteryFieldErrorDto> Errors);
