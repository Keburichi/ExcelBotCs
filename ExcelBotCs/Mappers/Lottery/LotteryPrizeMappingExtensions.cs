using ExcelBotCs.Models.DTO.Lottery;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.Lottery.Records;
using static ExcelBotCs.Mappers.Lottery.LotteryDiscordIdMapper;

namespace ExcelBotCs.Mappers.Lottery;

/// <summary>The prize pool DTOs (spec §5.5, §8).</summary>
public static class LotteryPrizeMappingExtensions
{
    public static PrizeResponse ToPrizeResponse<T>(this LotteryCommandResult<T> result, LotteryPrize? prize,
        LotteryPayoutRow? winner)
    {
        return new PrizeResponse(result.Success, result.Code, result.Message, prize?.ToPrizePoolItem(),
            winner?.ToPayoutDto(), result.ToFieldErrors());
    }

    public static PrizePoolItemDto ToPrizePoolItem(this LotteryPrize prize)
    {
        return new PrizePoolItemDto(
            prize.Id,
            prize.Name,
            prize.Status,
            DiscordId(prize.AwardedToDiscordId),
            prize.AwardedToName,
            prize.AwardedRoundKey,
            DiscordId(prize.AddedByDiscordId),
            prize.AddedAt);
    }
}
