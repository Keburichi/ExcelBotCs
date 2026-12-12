using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     One non-Gil prize item (spec §5.5): the pool entry, its state and — once awarded — the winner it belongs to.
///     The item is indivisible, so an awarded entry names exactly one winner and one round.
/// </summary>
public sealed record PrizePoolItemDto(
    string Id,
    string Name,
    LotteryPrizePoolStatus Status,
    string? AwardedToDiscordId,
    string? AwardedToName,
    LotteryRoundKey? AwardedRoundKey,
    string? AddedByDiscordId,
    DateTime AddedAt);
