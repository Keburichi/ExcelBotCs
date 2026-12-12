using ExcelBotCs.Utilities;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     One winner card of the member history timeline (spec §5.8). <see cref="Date" /> is the card date
///     (<c>DD.MM.YY</c>), <see cref="DiscordId" /> is a string because a Discord snowflake exceeds the range a
///     JavaScript number represents exactly, and <see cref="AvatarUrl" /> is present only when the winner is still a
///     member. Payout status is admin-only and intentionally absent.
/// </summary>
public sealed record LotteryHistoryItemDto(
    string Id,
    LotteryRoundKey RoundKey,
    string Date,
    string DisplayName,
    string? DiscordId,
    string? AvatarUrl,
    int Guess,
    long GilPrize,
    IReadOnlyList<string> PrizeItems);
