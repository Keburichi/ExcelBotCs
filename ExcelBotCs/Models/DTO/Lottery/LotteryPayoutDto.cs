using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     One winner row of the admin payouts table: the round, the guess, the Gil share, the bonus items, and the payout
///     state with its actor, time and note (spec §5.4, §5.9). The <c>BonusItems</c> list is the one the public history
///     card reads, so an assigned pool prize is visible in both places.
/// </summary>
public sealed record LotteryPayoutDto(
    string Id,
    LotteryRoundKey RoundKey,
    string? DiscordId,
    string DisplayName,
    int Guess,
    long GilPrize,
    IReadOnlyList<string> Items,
    LotteryPayoutStatus PayoutStatus,
    string? PayoutActorDiscordId,
    DateTime? PayoutAt,
    string? PayoutNote);
