using ExcelBotCs.Models.DTO.Lottery;
using ExcelBotCs.Services.Lottery.Records;
using static ExcelBotCs.Mappers.Lottery.LotteryDiscordIdMapper;

namespace ExcelBotCs.Mappers.Lottery;

/// <summary>The payouts table DTOs (spec §8).</summary>
public static class LotteryPayoutMappingExtensions
{
    public static LotteryPayoutDto ToPayoutDto(this LotteryPayoutRow row)
    {
        return new LotteryPayoutDto(
            row.Id,
            row.RoundKey,
            DiscordId(row.DiscordId),
            row.DisplayName,
            row.Guess,
            row.GilPrize,
            row.Items,
            row.PayoutStatus,
            DiscordId(row.PayoutActorDiscordId),
            row.PayoutAt,
            row.PayoutNote);
    }
}
